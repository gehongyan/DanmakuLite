using System.Text.Json;
using DanmakuLite.Bilibili.Messages.Gifts;
using DanmakuLite.Bilibili.Messages.Senders;
using static DanmakuLite.Bilibili.Api.ApiFields;

namespace DanmakuLite.Bilibili.Messages.Interactions;

internal static class InteractionReader
{
    private const int MaxNoticeLength = 512 + SenderName.MaxLength;

    internal static void Read(string command, JsonElement packet, DateTimeOffset now, Action<LiveMessage> publish)
    {
        JsonElement data = Field(packet, "data");
        if (data.ValueKind != JsonValueKind.Object)
        {
            return;
        }

        LiveMessage? message = command switch
        {
            "INTERACT_WORD" or "INTERACT_WORD_V2" => Word(packet, data, now),
            "USER_TOAST_MSG" or "USER_TOAST_MSG_V2" or "GUARD_BUY" => Guard(packet, data, now),
            "ENTRY_EFFECT_MUST_RECEIVE" => UserAction("ENTRY_EFFECT", packet, data, now),
            "ENTRY_EFFECT" or "LIKE_INFO_V3_CLICK" or "USER_VIRTUAL_MVP" => UserAction(command, packet, data, now),
            _ => null
        };
        if (message != null)
        {
            publish(message);
        }
    }

    private static LiveMessage? Word(JsonElement packet, JsonElement data, DateTimeOffset now)
    {
        InteractionWord? word = ProtobufPayload.Decode<InteractionWord>(Text(data, "pb"));
        long? type = word?.Type ?? Number(data, "msg_type");
        (LiveEventKind kind, string? text) = type switch
        {
            1 => (LiveEventKind.Enter, "进入了直播间"),
            2 => (LiveEventKind.Follow, "关注了主播"),
            3 => (LiveEventKind.Share, "分享了直播间"),
            4 => (LiveEventKind.Follow, "特别关注了主播"),
            5 => (LiveEventKind.Follow, "与主播互相关注"),
            _ => (default, "")
        };
        if (text.Length == 0)
        {
            return null;
        }

        JsonElement user = Field(data, "uinfo");
        long uid = word?.UserId ?? UserId(data, user);
        string name = word != null ? SenderName.Read(word.Nickname) ?? "" : Name(data, user);
        if (uid < 0 || uid == 0 && name.Length == 0)
        {
            return null;
        }

        long trigger = word?.TriggerTime ?? Number(data, "trigger_time") ?? 0;
        long stamp = word?.Timestamp ?? Number(data, "timestamp") ?? 0;
        if (stamp <= 0)
        {
            stamp = trigger;
        }

        string? id = uid > 0 && stamp > 0
            ? $"word-{type}-{uid}-{(trigger > 0 ? trigger : stamp)}" : PacketId(packet);
        SenderInfo sender = word == null
            ? SenderInfo.Read(data, user, uid)
            : SenderInfo.ReadProto(data, word.Sender, uid);
        if (word != null)
        {
            name = SenderName.FromProfile(name, word.Sender, uid, sender.IsAnonymous);
        }
        return new(MessageKind.Interaction, name, text, SentAt(stamp, now), id, UserId: uid)
        {
            Event = kind,
            IsAnonymous = sender.IsAnonymous,
            WealthLevel = sender.WealthLevel,
            Medal = sender.IsAnonymous ? null : word == null
                ? FanMedal.Read(Field(data, "fans_medal"), user, uid) : ReadMedal(word)
        };
    }

    private static FanMedal? ReadMedal(InteractionWord word)
    {
        SenderMedal? worn = word.Sender is { } sender && sender.BelongsTo(word.UserId) ? sender.Medal : null;
        return word.Medal is { } medal ? medal.Read(worn) : worn?.Read();
    }

    private static LiveMessage? Guard(JsonElement packet, JsonElement data, DateTimeOffset now)
    {
        // USER_TOAST_MSG_V2 把付款人、主播、大航海和支付数据分开，展示的是付款人。
        JsonElement sender = Field(data, "sender_uinfo");
        JsonElement guard = Field(data, "guard_info");
        JsonElement pay = Field(data, "pay_info");
        long uid = UserId(data, sender);
        string notice = Clean(Text(data, "toast_msg"), MaxNoticeLength);
        string name = Name(data, sender, MarkedName(notice));
        if (uid < 0 || uid == 0 && name.Length == 0)
        {
            return null;
        }

        string role = (Number(guard, "guard_level") ?? Number(data, "guard_level")) switch
        {
            1 => "总督",
            2 => "提督",
            3 => "舰长",
            _ => FirstLabel(Text(guard, "role_name"), Text(data, "role_name"), Text(data, "gift_name"))
        };
        if (role.Length == 0)
        {
            return null;
        }

        long count = Number(pay, "num") ?? Number(data, "num") ?? 1;
        if (count is <= 0 or > int.MaxValue)
        {
            return null;
        }

        string unit = Text(pay, "unit");
        if (unit.Length == 0)
        {
            unit = Text(data, "unit");
        }

        string amount = unit switch
        {
            "月" or "个月" => $" · {count} 个月",
            "年" or "天" => $" · {count} {unit}",
            _ => count > 1 ? $" × {count}" : ""
        };
        // 不同版本的 op_type 语义不一致。只按去除用户名后的明确文案区分续费。
        int end = notice.LastIndexOf("%>", StringComparison.Ordinal);
        string action = end >= 0 ? notice[(end + 2)..] : notice;
        bool renew = action.Contains("续费");
        string verb = renew ? "续费了" : action.Contains("开通") ? "开通了" : "支持了";
        long stamp = Number(guard, "start_time") ?? Number(data, "start_time") ?? 0;
        // GUARD_BUY 没有支付流水号，用三种推送共有的购买字段合并。
        string? id = uid > 0 && stamp > 0 ? $"guard-{uid}-{role}-{stamp}-{count}"
            : OpaqueId("guard", Field(pay, "payflow_id"))
                ?? OpaqueId("guard", Field(data, "payflow_id")) ?? PacketId(packet);
        SenderInfo identity = SenderInfo.Read(data, sender, uid);
        return new(MessageKind.Interaction, name, verb + role + amount, SentAt(stamp, now), id, (int)count, UserId: uid)
        {
            Event = renew ? LiveEventKind.GuardRenew : LiveEventKind.Guard,
            IsAnonymous = identity.IsAnonymous,
            WealthLevel = identity.WealthLevel
        };
    }

    private static LiveMessage? UserAction(string command, JsonElement packet, JsonElement data, DateTimeOffset now)
    {
        JsonElement user = Field(data, "uinfo");
        long uid = UserId(data, user);
        string name = command == "ENTRY_EFFECT"
            ? Name(data, user, MarkedName(Text(data, "copy_writing")), MarkedName(Text(data, "copy_writing_v2")))
            : Name(data, user);
        if (uid < 0 || uid == 0 && name.Length == 0)
        {
            return null;
        }

        long stamp = Number(data, "timestamp") ?? Number(data, "trigger_time") ?? 0;
        string? id = PacketId(packet);
        long count = 1;
        LiveEventKind kind;
        string text;
        switch (command)
        {
            case "ENTRY_EFFECT":
                kind = LiveEventKind.EntryEffect;
                text = "进入了直播间";
                if (id == null && uid > 0 && stamp > 0)
                {
                    id = $"entry-{uid}-{stamp}";
                }

                break;
            case "LIKE_INFO_V3_CLICK":
                kind = LiveEventKind.Like;
                text = "为主播点赞";
                break;
            default:
                kind = LiveEventKind.Mvp;
                string goods = Clean(Text(data, "goods_name"), 128);
                count = Number(data, "goods_num") ?? 1;
                if (goods.Length == 0 || count is <= 0 or > int.MaxValue)
                {
                    return null;
                }

                text = Text(data, "action") == "解锁" ? $"解锁了{goods}" : $"虚拟特权 · {goods}";
                if (count > 1)
                {
                    text += $" × {count}";
                }

                id = OpaqueId("mvp", Field(data, "order_id")) ?? id;
                break;
        }
        JsonElement legacy = Field(data, "wealthy_info");
        long? level = Number(legacy, "uid") is > 0 and var owner && owner != uid ? null : Number(legacy, "level");
        SenderInfo sender = SenderInfo.Read(data, user, uid, level);
        int guardLevel = kind == LiveEventKind.EntryEffect
            ? sender.ReadGuardLevel(user, uid, Number(data, "guard_level") ?? Number(data, "privilege_type")) : 0;
        if (guardLevel > 0)
        {
            kind = LiveEventKind.GuardEntry;
        }

        return new(MessageKind.Interaction, name, text, SentAt(stamp, now), id, (int)count, UserId: uid)
        {
            Event = kind,
            GuardLevel = guardLevel,
            IsAnonymous = sender.IsAnonymous,
            WealthLevel = sender.WealthLevel,
            Medal = sender.IsAnonymous ? null : FanMedal.Read(Field(data, "fans_medal"), user, uid)
        };
    }

    private static long UserId(JsonElement data, JsonElement user) => Number(data, "uid") ?? Number(user, "uid") ?? 0;

    private static string Name(JsonElement data, JsonElement user, string? display = null, string? alternate = null)
    {
        string name = SenderName.Read(Text(data, "uname")) ?? SenderName.Read(Text(data, "username"))
            ?? SenderName.Read(display) ?? SenderName.Read(alternate) ?? "";
        if (name.Length > 0 && !SenderName.IsAbbreviated(name))
        {
            return name;
        }

        JsonElement profile = Field(user, "base");
        if (SenderInfo.IsHidden(data) || SenderInfo.IsHidden(user) || SenderInfo.IsHidden(profile))
        {
            return name;
        }

        if (name.Length == 0)
        {
            return Number(data, "uid") is { } id && id != Number(user, "uid")
                ? "" : SenderName.Read(Text(profile, "name")) ?? "";
        }

        name = SenderName.FromProfile(name, user, UserId(data, user), anonymous: false);
        name = SenderName.Complete(name, Text(data, "username"));
        name = SenderName.Complete(name, display);
        return SenderName.Complete(name, alternate);
    }

    private static string FirstLabel(string first, string second, string? fallback) =>
        Clean(first.Length > 0 ? first : second.Length > 0 ? second : fallback);

    private static string? MarkedName(string text)
    {
        if (text.Length > MaxNoticeLength)
        {
            return null;
        }

        int start = text.IndexOf("<%", StringComparison.Ordinal);
        if (start < 0)
        {
            return null;
        }

        int end = text.IndexOf("%>", start + 2, StringComparison.Ordinal);
        return end > start + 2 ? text[(start + 2)..end] : null;
    }

    private static string Clean(string? text, int max = 96) =>
        text?.Trim() is { Length: > 0 } value && value.Length <= max && !value.Any(char.IsControl) ? value : "";

    private static string? PacketId(JsonElement packet) => OpaqueId("interaction", Field(packet, "msg_id"));

    private static string? OpaqueId(string prefix, JsonElement field)
    {
        string? value = field.ValueKind switch
        {
            JsonValueKind.Number => field.GetRawText(),
            JsonValueKind.String => field.GetString()?.Trim(),
            _ => null
        };
        return MessageFields.OpaqueId(prefix, value);
    }

    private static DateTimeOffset SentAt(long stamp, DateTimeOffset now)
    {
        // trigger_time 使用纳秒，timestamp 和 start_time 通常为秒。
        while (stamp >= 10_000_000_000_000)
        {
            stamp /= 1000;
        }

        return MessageFields.SentAt(stamp, now);
    }
}
