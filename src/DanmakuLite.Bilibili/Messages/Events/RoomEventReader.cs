using System.Globalization;
using System.Text.Json;
using static DanmakuLite.Bilibili.Api.ApiFields;

namespace DanmakuLite.Bilibili.Messages.Events;

internal static class RoomEventReader
{
    internal static void Read(string command, JsonElement packet, DateTimeOffset now, Action<LiveMessage> publish)
    {
        if (packet.ValueKind != JsonValueKind.Object) return;
        var data = Field(packet, "data");
        void Emit(LiveEventKind kind, string? text, string? name = null, string? id = null, string? withoutNames = null)
        {
            if (Clean(text) is not { } body) return;
            id ??= Value(packet, "msg_id", 256) ?? PositiveId(packet, "msg_id");
            var key = string.IsNullOrEmpty(id) || id == "0" ? null : $"room-{kind}-{id}";
            // 只有明确的发送者字段才能标识活动发起人。开奖名单、房管、PK 对手等不能用来推断发送者。
            long senderId = 0;
            SenderInfo sender = default;
            FanMedal? medal = null;
            if (kind is LiveEventKind.RedPacketStart or LiveEventKind.LotteryStart or LiveEventKind.Effect or LiveEventKind.Activity)
            {
                var user = Field(data, "sender_uinfo");
                var profileId = Number(user, "uid");
                senderId = Number(data, "sender_uid") ?? profileId ?? 0;
                sender = SenderInfo.Read(data, user, senderId);
                if (sender.IsAnonymous)
                    name = kind == LiveEventKind.RedPacketStart ? "神秘人" : null;
                else if (profileId == null || profileId == senderId)
                {
                    if (kind == LiveEventKind.Effect)
                        name = Value(Field(user, "base"), "name", 64);
                    if (senderId > 0) medal = FanMedal.Read(default, user, senderId);
                }
            }
            publish(new LiveMessage(MessageKind.Interaction, name ?? "", body, now, key, UserId: senderId)
            {
                Event = kind, TextWithoutNames = withoutNames, IsAnonymous = sender.IsAnonymous,
                WealthLevel = sender.WealthLevel, Medal = medal
            });
        }

        switch (command)
        {
            case "ANCHOR_LOT_START":
            case "ANCHOR_LOT_END":
            case "ANCHOR_LOT_AWARD":
                var lotteryId = PositiveId(data, "id");
                var prize = Value(data, "award_name", 128);
                if (prize != null && Number(data, "award_num") is > 1 and var amount) prize += $" × {amount}";
                if (command == "ANCHOR_LOT_END")
                {
                    // END 只有抽奖 ID，不能抢占稍后公布的中奖名单。
                    if (lotteryId != null) Emit(LiveEventKind.LotteryAward, "天选时刻已结束", id: $"end-{lotteryId}");
                }
                else if (command == "ANCHOR_LOT_AWARD")
                {
                    var winners = Winners(Field(data, "award_users"), out var count);
                    if (lotteryId != null || prize != null || winners != null)
                        Emit(LiveEventKind.LotteryAward, Join("天选开奖", prize, winners), id: lotteryId,
                            withoutNames: Join("天选开奖", prize, count));
                }
                else
                {
                    var phrase = Value(data, "danmu", 128);
                    if (lotteryId != null || prize != null || phrase != null)
                        Emit(LiveEventKind.LotteryStart, Join("天选时刻开始", prize,
                            phrase == null ? null : $"口令「{phrase}」", Value(data, "require_text", 128)), id: lotteryId);
                }
                break;

            case "POPULARITY_RED_POCKET_START":
            case "POPULARITY_RED_POCKET_V2_START":
                var lot = PositiveId(data, "lot_id");
                var sender = IsMystery(data) ? "神秘人" : Value(data, "sender_name", 64);
                if (lot == null && sender == null) break;
                var type = Number(data, "rp_type") switch { 1 => "礼物红包", 2 => "上舰红包", 3 => "电池红包", _ => "红包" };
                Emit(LiveEventKind.RedPacketStart, $"发放了{type}", sender, lot);
                break;
            case "POPULARITY_RED_POCKET_WINNER_LIST":
            case "POPULARITY_RED_POCKET_V2_WINNER_LIST":
                var result = Winners(Field(data, "winner_info"), out var winnerCount, Number(data, "total_num"));
                if (result != null || PositiveId(data, "lot_id") != null)
                    Emit(LiveEventKind.RedPacketAward, Join("红包开奖", result), id: PositiveId(data, "lot_id"),
                        withoutNames: Join("红包开奖", winnerCount));
                break;

            case "COMMON_NOTICE_DANMAKU":
                Emit(LiveEventKind.Notice, Segments(Field(data, "content_segments")));
                break;
            case "NOTICE_MSG":
                Emit(LiveEventKind.Notice, PlainText(Value(packet, "msg_self") ?? Value(packet, "msg_common") ??
                    Value(data, "msg_self") ?? Value(data, "msg_common")));
                break;
            case "EFFECT_DANMAKU_MSG":
                var goods = Field(data, "goods_info");
                var gift = Value(goods, "name", 128) is { } label
                    ? $"{Value(goods, "action", 32)}{label}{Value(goods, "num", 16)}" : null;
                Emit(LiveEventKind.Effect, Join(gift, Value(goods, "text") ?? Value(data, "text")));
                break;
            case "DANMU_ACTIVITY_CONFIG":
                // mock_options、material_conf 只是动画配置，不能把示例弹幕重新投递。
                Emit(LiveEventKind.Activity, Value(data, "title") ?? Value(data, "content") ?? Value(data, "text"));
                break;

            case "ROOM_CHANGE":
                var title = Value(data, "title", 256);
                var area = Value(data, "area_name", 64) ?? Value(data, "parent_area_name", 64);
                if (title != null || area != null)
                    publish(new LiveMessage(MessageKind.Interaction, "", "", now)
                    {
                        Event = LiveEventKind.RoomChange, RoomTitle = title, RoomArea = area
                    });
                break;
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
            case "ROOM_BLOCK_MSG":
                var blocked = Value(data, "uname", 64) ?? Value(packet, "uname", 64);
                if (blocked != null || Number(data, "uid") > 0 || Number(packet, "uid") > 0)
                    Emit(LiveEventKind.Block, Join("被禁言", Value(data, "vaild_period", 64) ?? Value(data, "valid_period", 64)),
                        blocked ?? "用户");
                break;
            case "ROOM_ADMINS":
                var admins = Field(packet, "uids");
                if (admins.ValueKind != JsonValueKind.Array) admins = Field(data, "uids");
                if (admins.ValueKind == JsonValueKind.Array && admins.EnumerateArray().All(IsUserId))
                    Emit(LiveEventKind.AdminList, $"房管名单已更新，共 {admins.GetArrayLength()} 人");
                break;
            case "room_admin_entrance":
            case "ROOM_ADMIN_REVOKE":
                var admin = Value(packet, "uname", 64) ?? Value(data, "uname", 64);
                if (command == "room_admin_entrance")
                    Emit(LiveEventKind.AdminAdd, admin == null ? "新增一名房管" : "被设为房管", admin);
                else Emit(LiveEventKind.AdminRemove, admin == null ? "撤销一名房管" : "被撤销房管权限", admin);
                break;

            case "PK_BATTLE_PRE":
            case "PK_BATTLE_PRE_NEW":
            case "PK_BATTLE_START":
            case "PK_BATTLE_START_NEW":
            case "PK_BATTLE_END":
            case "PK_BATTLE_SETTLE":
            case "PK_BATTLE_SETTLE_NEW":
            case "PK_BATTLE_SETTLE_V2":
                var pkId = PositiveId(packet, "pk_id") ?? PositiveId(data, "pk_id");
                var stage = command switch
                {
                    "PK_BATTLE_PRE" or "PK_BATTLE_PRE_NEW" => "pre",
                    "PK_BATTLE_START" or "PK_BATTLE_START_NEW" => "start",
                    _ => "end"
                };
                var battle = stage switch
                {
                    "pre" => Join("PK 即将开始", Value(data, "uname", 64)),
                    "start" => "PK 开始",
                    _ => Join("PK 结束", Score(data))
                };
                Emit(LiveEventKind.Battle, battle, id: pkId == null ? null : $"{stage}-{pkId}",
                    withoutNames: stage == "pre" ? "PK 即将开始" : null);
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

    private static string? Score(JsonElement data)
    {
        var left = Number(Field(data, "init_info"), "votes");
        var right = Number(Field(data, "match_info"), "votes");
        return left >= 0 && right >= 0 ? $"{left} 比 {right}" : null;
    }

    private static string? PositiveId(JsonElement data, string key) =>
        Number(data, key) is > 0 and long id ? id.ToString(CultureInfo.InvariantCulture) : null;

    private static bool IsUserId(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Number => value.TryGetInt64(out var id) && id > 0,
        JsonValueKind.String => long.TryParse(value.GetString(), NumberStyles.None, CultureInfo.InvariantCulture, out var id) && id > 0,
        _ => false
    };

    private static bool IsMystery(JsonElement value) =>
        Field(value, "is_mystery").ValueKind == JsonValueKind.True || Number(value, "is_mystery") == 1;

    private static string? Winners(JsonElement list, out string? summary, long? total = null)
    {
        var count = list.ValueKind == JsonValueKind.Array ? list.GetArrayLength() : 0;
        if (total == null || total < count) total = count;
        summary = total > 0 ? $"{total} 人中奖" : null;
        if (summary == null) return null;
        var names = new List<string>(3);
        for (int i = 0; i < Math.Min(3, count); ++i)
        {
            var user = list[i];
            if (IsMystery(user)) continue;
            // 新旧红包名单都使用数组的第二项，天选名单则为对象。
            var name = user.ValueKind == JsonValueKind.Array && user.GetArrayLength() >= 2 &&
                user[1].ValueKind == JsonValueKind.String ? Clean(user[1].GetString(), 64) : Value(user, "uname", 64);
            if (name != null) names.Add(name);
        }
        if (names.Count == 0) return summary;
        var suffix = names.Count < total ? $"等 {total} 人" : "";
        return $"{string.Join("、", names)}{suffix}中奖";
    }

    private static string? Segments(JsonElement parts)
    {
        if (parts.ValueKind != JsonValueKind.Array || parts.GetArrayLength() > 64) return null;
        var content = new System.Text.StringBuilder();
        foreach (var part in parts.EnumerateArray())
        {
            if (Number(part, "type") == 2) continue;
            var text = Text(part, "text");
            if (text.Length + content.Length > 512) return null;
            content.Append(text);
        }
        return PlainText(content.ToString());
    }

    private static string? PlainText(string? text) => text?.Replace("<%", "").Replace("%>", "");

    private static string Join(params string?[] parts) => string.Join(" · ", parts.Where(p => !string.IsNullOrEmpty(p)));

    private static string? Value(JsonElement parent, string key, int max = 512) => Clean(Text(parent, key), max);

    private static string? Clean(string? value, int max = 512) =>
        value?.Trim() is { Length: > 0 } text && text.Length <= max && !text.Any(char.IsControl) ? text : null;
}
