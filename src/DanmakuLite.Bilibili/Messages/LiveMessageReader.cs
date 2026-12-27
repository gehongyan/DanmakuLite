using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using DanmakuLite.Bilibili.Messages.Events;
using DanmakuLite.Bilibili.Messages.Gifts;
using DanmakuLite.Bilibili.Messages.Interactions;
using ProtoBuf;

namespace DanmakuLite.Bilibili.Messages;

internal static class LiveMessageReader
{
    internal static string? Read(JsonElement packet, DateTimeOffset now, Action<LiveMessage> publish)
    {
        if (Property(packet, "cmd").ValueKind != JsonValueKind.String)
            packet = Property(packet, "msg");

        var command = Text(Property(packet, "cmd"));
        if (command is null) return null;
        var suffix = command.IndexOf(':');
        if (suffix >= 0) command = command[..suffix];

        var data = Property(packet, "data");
        switch (command)
        {
            case "DANMU_MSG":
                if (Chat(packet, now) is { } chat) publish(chat);
                break;
            case "DANMU_MSG_MIRROR":
                if (Chat(packet, now) is { } mirrored)
                    publish(mirrored with { Event = LiveEventKind.Mirror });
                break;
            case "RECALL_DANMU_MSG":
                // target_id 是用户标识，不能用来猜要删除的消息或清空用户历史。
                var messageId = ChatId(Property(data, "msg_id"));
                var target = Number(Property(data, "target_id"));
                if (target > 0 || messageId != null || Number(Property(data, "recall_type")) > 0)
                    publish(new(MessageKind.ChatRecall, "", "", now, messageId, UserId: target));
                break;
            case "SEND_GIFT":
                var blind = Property(data, "blind_gift");
                var box = blind.ValueKind == JsonValueKind.Object ? new BlindBox
                {
                    Name = Text(Property(blind, "original_gift_name")),
                    UnitPrice = Number(Property(blind, "original_gift_price"))
                } : null;
                var unitPrice = Number(Property(data, "price"));
                var images = Property(data, "gift_info");
                var item = new GiftItem
                {
                    Name = Text(Property(data, "giftName")) ?? Text(Property(data, "gift_name")),
                    Count = Number(Property(data, "num")),
                    Timestamp = Number(Property(data, "timestamp")),
                    CoinType = Text(Property(data, "coin_type")),
                    UnitPrice = unitPrice > 0 ? unitPrice : Number(Property(blind, "gift_tip_price")),
                    Transaction = Text(Property(data, "tid")),
                    Images = images.ValueKind == JsonValueKind.Object ? new GiftImages
                    {
                        Basic = Text(Property(images, "img_basic")),
                        Gif = Text(Property(images, "gif"))
                    } : null
                };
                var giftUid = Number(Property(data, "uid"));
                var payer = Property(data, "sender_uinfo");
                var giftSender = SenderInfo.Read(data, payer, giftUid, Number(Property(data, "wealth_level")));
                var badge = FanMedal.Read(Property(data, "medal_info"), payer, giftUid);
                if (Gift(item, Text(Property(data, "uname")), giftUid, now, badge, box, giftSender) is { } gift)
                    publish(gift);
                break;
            case "SEND_GIFT_V2":
                if (ReadBroadcast(Text(Property(data, "pb"))) is not { } broadcast) break;
                var batchSender = SenderInfo.ReadProto(data, broadcast.Sender, broadcast.UserId);
                var medal = broadcast.Sender?.Medal?.Read() ?? broadcast.Medal?.Read();
                foreach (var reward in broadcast.Gifts)
                {
                    if (Gift(reward, broadcast.Nickname, broadcast.UserId, now, medal, broadcast.Box, batchSender) is { } message)
                        publish(message);
                }
                break;
            case "SUPER_CHAT_MESSAGE":
                if (Number(Property(data, "id")) is > 0 and var id &&
                    Number(Property(data, "price")) is > 0 and var price &&
                    Text(Property(data, "message")) is { Length: > 0 and <= 512 } body)
                {
                    var sender = Property(data, "user_info");
                    var senderId = Number(Property(data, "uid"));
                    var user = Property(data, "uinfo");
                    var scSender = SenderInfo.Read(data, user, senderId);
                    var sent = SentAt(Number(Property(data, "start_time")), now);
                    publish(new(MessageKind.SuperChat, Name(Text(Property(sender, "uname"))), body, sent, $"sc-{id}",
                        Price: price, UserId: senderId)
                    {
                        IsAnonymous = scSender.IsAnonymous,
                        WealthLevel = scSender.WealthLevel,
                        Medal = scSender.IsAnonymous ? null : FanMedal.Read(Property(data, "medal_info"), user, senderId)
                    });
                }
                break;
            case "SUPER_CHAT_MESSAGE_DELETE":
                var ids = Property(data, "ids");
                if (ids.ValueKind != JsonValueKind.Array) break;
                foreach (var value in ids.EnumerateArray())
                {
                    if (Number(value) is > 0 and var removed)
                        publish(new(MessageKind.SuperChatDelete, "", "", now, $"sc-{removed}"));
                }
                break;
            case "INTERACT_WORD" or "INTERACT_WORD_V2" or "ENTRY_EFFECT" or "ENTRY_EFFECT_MUST_RECEIVE" or "USER_TOAST_MSG" or
                "USER_TOAST_MSG_V2" or "GUARD_BUY" or "LIKE_INFO_V3_CLICK" or "USER_VIRTUAL_MVP":
                InteractionReader.Read(command, packet, now, publish);
                break;
            // COMBO_SEND 和 SUPER_CHAT_MESSAGE_JPN 已有对应的原始事件。
            case "COMBO_SEND" or "SUPER_CHAT_MESSAGE_JPN":
                break;
            default:
                RoomEventReader.Read(command, packet, now, publish);
                break;
        }
        return command;
    }

    private static LiveMessage? Chat(JsonElement packet, DateTimeOffset now)
    {
        var info = Property(packet, "info");
        if (Text(At(info, 1)) is not { Length: > 0 and <= 512 } body) return null;
        var metadata = At(info, 0);
        var sender = At(info, 2);
        var uid = Number(At(sender, 0));
        var nickname = Text(At(sender, 1));
        var details = At(metadata, 15);
        var user = Property(details, "user");
        // info[16][0] 是荣耀等级，info[4][0] 是用户经验等级。
        var identity = SenderInfo.Read(details, user, uid, Number(At(At(info, 16), 0)));

        // Preserve the platform's masked name. Only use a matching public profile as a fallback.
        if (string.IsNullOrEmpty(nickname) && uid > 0)
        {
            var profile = Property(user, "base");
            if (!identity.IsAnonymous && Number(Property(user, "uid")) == uid &&
                Property(user, "anon").ValueKind is JsonValueKind.Null or JsonValueKind.Undefined &&
                Property(profile, "is_mystery").ValueKind == JsonValueKind.False)
                nickname = Text(Property(profile, "name"));
        }

        var emote = At(metadata, 13);
        bool standalone = Text(Property(emote, "emoticon_unique")) is { Length: > 0 };
        if (standalone && !(body.StartsWith('[') && body.EndsWith(']')))
            body = $"[{body}]";

        var id = ChatId(Property(packet, "msg_id")) ?? ChatId(Property(details, "id_str"));
        int guardLevel = identity.ReadGuardLevel(user, uid, Number(At(info, 7)));
        var emoticons = ChatEmoticon.Read(body, emote, details);
        bool emoticonOnly = standalone || ChatEmoticon.CoversBody(body, emoticons);
        return new(MessageKind.Chat, Name(nickname), body, SentAt(Number(At(metadata, 4)), now), id, UserId: uid)
        {
            Event = (guardLevel > 0, emoticonOnly) switch
            {
                (true, true) => LiveEventKind.GuardEmoticonChat,
                (true, false) => LiveEventKind.GuardChat,
                (false, true) => LiveEventKind.EmoticonChat,
                _ => null
            },
            GuardLevel = guardLevel,
            Emoticons = emoticons,
            IsAnonymous = identity.IsAnonymous,
            WealthLevel = identity.WealthLevel,
            Medal = identity.IsAnonymous ? null : FanMedal.Read(At(info, 3), user, uid)
        };
    }

    private static string? ChatId(JsonElement value)
    {
        var key = Text(value) ?? (Number(value) > 0 ? value.GetRawText() : null);
        return key is { Length: > 0 and <= 256 } && key != "0" ? $"chat-{key}" : null;
    }

    private static LiveMessage? Gift(GiftItem item, string? nickname, long uid, DateTimeOffset now, FanMedal? medal,
        BlindBox? box, SenderInfo sender)
    {
        if (item.Name?.Trim() is not { Length: > 0 and <= 128 } label ||
            item.Count is <= 0 or > int.MaxValue) return null;

        // Both wire versions can carry the same transaction. Keep only an opaque key for de-duplication.
        var id = item.Transaction is { Length: > 0 and <= 256 } tid && tid != "0"
            ? "gift-" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(tid)).AsSpan(0, 12))
            : null;
        // total_coin 可能受折扣或盲盒影响。礼物显示标价合计，盲盒只显示每盒标价。
        bool gold = item.CoinType == "gold";
        var price = gold && item.UnitPrice > 0 ? item.UnitPrice / 1000m * item.Count : 0;
        var boxName = box?.Name?.Trim() is { Length: > 0 and <= 128 } title && !title.Any(char.IsControl) ? title : null;
        return new(MessageKind.Gift, Name(nickname), label, SentAt(item.Timestamp, now), id,
            (int)item.Count, price, uid)
        {
            IsAnonymous = sender.IsAnonymous,
            WealthLevel = sender.WealthLevel,
            Medal = sender.IsAnonymous ? null : medal,
            GiftIconUrl = item.Images?.Read(),
            BoxName = boxName,
            BoxUnitPrice = gold && boxName != null && box is { UnitPrice: > 0 } ? box.UnitPrice / 1000m : null
        };
    }

    private static GiftBroadcast? ReadBroadcast(string? encoded)
    {
        if (encoded is not { Length: > 0 and <= 131072 }) return null;
        try
        {
            return Serializer.Deserialize<GiftBroadcast>(Convert.FromBase64String(encoded).AsSpan());
        }
        catch (Exception error) when (error is FormatException or IOException or ProtoException or OverflowException
            or ArgumentException or InvalidOperationException)
        {
            // An invalid gift must not discard later messages in the same packet.
            return null;
        }
    }

    private static string Name(string? value) =>
        value?.Trim() is { Length: > 0 and <= 96 } name ? name : "";

    private static DateTimeOffset SentAt(long stamp, DateTimeOffset now)
    {
        if (stamp <= 0) return now;
        if (stamp < 10_000_000_000) stamp *= 1000;
        return stamp >= now.ToUnixTimeMilliseconds() ? now : DateTimeOffset.FromUnixTimeMilliseconds(stamp);
    }

    private static JsonElement Property(JsonElement value, string name) =>
        value.ValueKind == JsonValueKind.Object && value.TryGetProperty(name, out var item) ? item : default;

    private static JsonElement At(JsonElement value, int index) =>
        value.ValueKind == JsonValueKind.Array && value.GetArrayLength() > index ? value[index] : default;

    private static string? Text(JsonElement value) =>
        value.ValueKind == JsonValueKind.String ? value.GetString()?.Trim() : null;

    private static long Number(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Number when value.TryGetInt64(out var number) => number,
        JsonValueKind.String when long.TryParse(value.GetString(), out var number) => number,
        _ => 0
    };
}
