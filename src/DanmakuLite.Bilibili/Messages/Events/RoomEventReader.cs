using System.Globalization;
using System.Text.Json;
using DanmakuLite.Bilibili.Messages.Senders;
using static DanmakuLite.Bilibili.Api.ApiFields;
using static DanmakuLite.Bilibili.Messages.Events.RoomEventText;

namespace DanmakuLite.Bilibili.Messages.Events;

internal readonly struct RoomEventReader(
    JsonElement packet,
    JsonElement data,
    DateTimeOffset now,
    Action<LiveMessage> publish)
{
    internal static void Read(string command, JsonElement packet, DateTimeOffset now, Action<LiveMessage> publish)
    {
        if (packet.ValueKind != JsonValueKind.Object)
        {
            return;
        }

        RoomEventReader reader = new(packet, Field(packet, "data"), now, publish);
        reader.Dispatch(command);
    }

    private void Dispatch(string command)
    {
        switch (command)
        {
            case "ANCHOR_LOT_START" or "ANCHOR_LOT_END" or "ANCHOR_LOT_AWARD":
                Lottery(command);
                break;
            case "POPULARITY_RED_POCKET_START" or "POPULARITY_RED_POCKET_V2_START":
                RedPacket();
                break;
            case "POPULARITY_RED_POCKET_WINNER_LIST" or "POPULARITY_RED_POCKET_V2_WINNER_LIST":
                RedPacketAward();
                break;
            case "COMMON_NOTICE_DANMAKU":
                Emit(LiveEventKind.Notice, Segments(Field(data, "content_segments")));
                break;
            case "NOTICE_MSG":
                string? message = Value(packet, "msg_self") ?? Value(packet, "msg_common")
                    ?? Value(data, "msg_self") ?? Value(data, "msg_common");
                Emit(LiveEventKind.Notice, PlainText(message));
                break;
            case "EFFECT_DANMAKU_MSG":
                Effect();
                break;
            case "DANMU_ACTIVITY_CONFIG":
                // mock_options、material_conf 只是动画配置，不能把示例弹幕重新投递。
                Emit(LiveEventKind.Activity, Value(data, "title") ?? Value(data, "content") ?? Value(data, "text"));
                break;
            case "ROOM_CHANGE":
                RoomChange();
                break;
            case "LIVE" or "PREPARING" or "WARNING" or "CUT_OFF" or "ROOM_SILENT_ON" or "ROOM_SILENT_OFF":
                RoomState(command);
                break;
            case "ROOM_BLOCK_MSG" or "ROOM_ADMINS" or "room_admin_entrance" or "ROOM_ADMIN_REVOKE":
                Moderation(command);
                break;
            case "PK_BATTLE_PRE" or "PK_BATTLE_PRE_NEW" or "PK_BATTLE_START" or "PK_BATTLE_START_NEW"
                or "PK_BATTLE_END" or "PK_BATTLE_SETTLE" or "PK_BATTLE_SETTLE_NEW" or "PK_BATTLE_SETTLE_V2":
                Battle(command);
                break;
            case "PK_BATTLE_MATCH_TIMEOUT":
                Emit(LiveEventKind.Battle, "PK 匹配超时");
                break;
            case "PK_BATTLE_GIFT":
            case "PK_BATTLE_SPECIAL_GIFT":
                Emit(LiveEventKind.Battle, Value(data, "gift_msg"));
                break;
            // PK_BATTLE_PROCESS 会持续推送比分，不逐条添加到消息流。
            default:
                RoomStatisticReader.Read(command, data, now, publish);
                break;
        }
    }

    private void Lottery(string command)
    {
        string? id = PositiveId(data, "id");
        if (command == "ANCHOR_LOT_END")
        {
            // END 只有抽奖 ID，不能抢占稍后公布的中奖名单。
            if (id != null)
            {
                Emit(LiveEventKind.LotteryAward, "天选时刻已结束", id: $"end-{id}");
            }

            return;
        }

        string? prize = Value(data, "award_name", 128);
        if (prize != null && Number(data, "award_num") is > 1 and var amount)
        {
            prize += $" × {amount}";
        }

        if (command == "ANCHOR_LOT_AWARD")
        {
            string? winners = Winners(Field(data, "award_users"), out string? count);
            if (id != null || prize != null || winners != null)
            {
                Emit(LiveEventKind.LotteryAward, Join("天选开奖", prize, winners), id: id,
                    withoutNames: Join("天选开奖", prize, count));
            }

            return;
        }

        string? phrase = Value(data, "danmu", 128);
        if (id == null && prize == null && phrase == null)
        {
            return;
        }

        string? instruction = phrase == null ? null : $"口令「{phrase}」";
        string announcement = Join("天选时刻开始", prize, instruction, Value(data, "require_text", 128));
        Emit(LiveEventKind.LotteryStart, announcement, id: id);
    }

    private void RedPacket()
    {
        string? id = PositiveId(data, "lot_id");
        string? sender = IsMystery(data) ? "神秘人" : SenderName.Read(Text(data, "sender_name"));
        if (id == null && sender == null)
        {
            return;
        }

        string type = Number(data, "rp_type") switch
        {
            1 => "礼物红包",
            2 => "上舰红包",
            3 => "电池红包",
            _ => "红包"
        };
        Emit(LiveEventKind.RedPacketStart, $"发放了{type}", sender, id);
    }

    private void RedPacketAward()
    {
        string? id = PositiveId(data, "lot_id");
        string? result = Winners(Field(data, "winner_info"), out string? count, Number(data, "total_num"));
        if (result != null || id != null)
        {
            Emit(LiveEventKind.RedPacketAward, Join("红包开奖", result), id: id,
                withoutNames: Join("红包开奖", count));
        }
    }

    private void Effect()
    {
        JsonElement goods = Field(data, "goods_info");
        string? gift = Value(goods, "name", 128) is { } label
            ? $"{Value(goods, "action", 32)}{label}{Value(goods, "num", 16)}" : null;
        Emit(LiveEventKind.Effect, Join(gift, Value(goods, "text") ?? Value(data, "text")));
    }

    private void RoomChange()
    {
        string? title = Value(data, "title", 256);
        string? area = Value(data, "area_name", 64) ?? Value(data, "parent_area_name", 64);
        if (title != null || area != null)
        {
            publish(new LiveMessage(MessageKind.Interaction, "", "", now)
            {
                Event = LiveEventKind.RoomChange,
                RoomTitle = title,
                RoomArea = area
            });
        }
    }

    private void RoomState(string command)
    {
        switch (command)
        {
            case "LIVE":
                Emit(LiveEventKind.LiveStart, "主播开播了");
                break;
            case "PREPARING":
                Emit(LiveEventKind.LiveEnd, "主播下播了");
                break;
            case "WARNING":
                Emit(LiveEventKind.Warning, Value(packet, "msg") ?? Value(data, "msg") ?? "直播间收到平台警告");
                break;
            case "CUT_OFF":
                Emit(LiveEventKind.CutOff, Join("直播被切断", Value(packet, "msg") ?? Value(data, "msg")));
                break;
            case "ROOM_SILENT_ON":
                Emit(LiveEventKind.SilentOn, Value(data, "msg") ?? "直播间已开启发言限制");
                break;
            case "ROOM_SILENT_OFF":
                Emit(LiveEventKind.SilentOff, Value(data, "msg") ?? "直播间已解除发言限制");
                break;
        }
    }

    private void Moderation(string command)
    {
        switch (command)
        {
            case "ROOM_BLOCK_MSG":
                string? blocked = SenderName.Read(Text(data, "uname")) ?? SenderName.Read(Text(packet, "uname"));
                if (blocked == null && !(Number(data, "uid") > 0 || Number(packet, "uid") > 0))
                {
                    return;
                }

                string? period = Value(data, "vaild_period", 64) ?? Value(data, "valid_period", 64);
                Emit(LiveEventKind.Block, Join("被禁言", period), blocked ?? "用户");
                break;
            case "ROOM_ADMINS":
                JsonElement admins = Field(packet, "uids");
                if (admins.ValueKind != JsonValueKind.Array)
                {
                    admins = Field(data, "uids");
                }

                if (admins.ValueKind == JsonValueKind.Array && admins.EnumerateArray().All(IsUserId))
                {
                    Emit(LiveEventKind.AdminList, $"房管名单已更新，共 {admins.GetArrayLength()} 人");
                }

                break;
            case "room_admin_entrance":
            case "ROOM_ADMIN_REVOKE":
                string? admin = SenderName.Read(Text(packet, "uname")) ?? SenderName.Read(Text(data, "uname"));
                if (command == "room_admin_entrance")
                {
                    Emit(LiveEventKind.AdminAdd, admin == null ? "新增一名房管" : "被设为房管", admin);
                }
                else
                {
                    Emit(LiveEventKind.AdminRemove, admin == null ? "撤销一名房管" : "被撤销房管权限", admin);
                }

                break;
        }
    }

    private void Battle(string command)
    {
        string? pkId = PositiveId(packet, "pk_id") ?? PositiveId(data, "pk_id");
        string stage = command switch
        {
            "PK_BATTLE_PRE" or "PK_BATTLE_PRE_NEW" => "pre",
            "PK_BATTLE_START" or "PK_BATTLE_START_NEW" => "start",
            _ => "end"
        };
        string battle = stage switch
        {
            "pre" => Join("PK 即将开始", SenderName.Read(Text(data, "uname"))),
            "start" => "PK 开始",
            _ => Join("PK 结束", Score(data))
        };
        Emit(LiveEventKind.Battle, battle, id: pkId == null ? null : $"{stage}-{pkId}",
            withoutNames: stage == "pre" ? "PK 即将开始" : null);
    }

    private void Emit(
        LiveEventKind kind,
        string? text,
        string? name = null,
        string? id = null,
        string? withoutNames = null)
    {
        // 开奖、PK 文案拼接后可能额外包含最多三位参与者的昵称。
        int limit = withoutNames == null ? 512 : 512 + 3 * SenderName.MaxLength;
        if (Clean(text, limit) is not { } body)
        {
            return;
        }

        id ??= Value(packet, "msg_id", 256) ?? PositiveId(packet, "msg_id");
        string? key = string.IsNullOrEmpty(id) || id == "0" ? null : $"room-{kind}-{id}";
        // 只有明确的发送者字段才能标识活动发起人。开奖名单、房管、PK 对手等不能用来推断发送者。
        long senderId = 0;
        SenderInfo sender = default;
        FanMedal? medal = null;
        if (kind is LiveEventKind.RedPacketStart or LiveEventKind.LotteryStart or LiveEventKind.Effect
            or LiveEventKind.Activity)
        {
            JsonElement user = Field(data, "sender_uinfo");
            long? profileId = Number(user, "uid");
            senderId = Number(data, "sender_uid") ?? profileId ?? 0;
            sender = SenderInfo.Read(data, user, senderId);
            if (sender.IsAnonymous)
            {
                name = kind == LiveEventKind.RedPacketStart ? "神秘人" : null;
            }
            else if (profileId == null || profileId == senderId)
            {
                if (kind == LiveEventKind.Effect)
                {
                    name = SenderName.Read(Text(Field(user, "base"), "name"));
                }
                else if (name != null)
                {
                    name = SenderName.FromProfile(name, user, senderId, sender.IsAnonymous);
                }

                if (senderId > 0)
                {
                    medal = FanMedal.Read(default, user, senderId);
                }
            }
        }
        publish(new LiveMessage(MessageKind.Interaction, name ?? "", body, now, key, UserId: senderId)
        {
            Event = kind,
            TextWithoutNames = withoutNames,
            IsAnonymous = sender.IsAnonymous,
            WealthLevel = sender.WealthLevel,
            Medal = medal
        });
    }

    private static string? PositiveId(JsonElement data, string key) =>
        Number(data, key) is { } id && id > 0 ? id.ToString(CultureInfo.InvariantCulture) : null;

    private static bool IsUserId(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Number => value.TryGetInt64(out long id) && id > 0,
        JsonValueKind.String => long.TryParse(value.GetString(), NumberStyles.None, CultureInfo.InvariantCulture,
            out long id) && id > 0,
        _ => false
    };
}
