using System.Text.Json;
using DanmakuLite.Bilibili.Messages.Senders;
using static DanmakuLite.Bilibili.Api.ApiFields;
using static DanmakuLite.Bilibili.Messages.MessageFields;

namespace DanmakuLite.Bilibili.Messages.Gifts;

internal static class GiftReader
{
    internal static LiveMessage? Read(JsonElement data, DateTimeOffset now)
    {
        JsonElement blind = Field(data, "blind_gift");
        BlindBox? box = blind.ValueKind == JsonValueKind.Object ? new BlindBox
        {
            Name = Text(Field(blind, "original_gift_name")),
            UnitPrice = Number(Field(blind, "original_gift_price"))
        } : null;
        long unitPrice = Number(Field(data, "price"));
        JsonElement images = Field(data, "gift_info");
        GiftItem item = new()
        {
            Name = Text(Field(data, "giftName")) ?? Text(Field(data, "gift_name")),
            Count = Number(Field(data, "num")),
            Timestamp = Number(Field(data, "timestamp")),
            CoinType = Text(Field(data, "coin_type")),
            UnitPrice = unitPrice > 0 ? unitPrice : Number(Field(blind, "gift_tip_price")),
            Transaction = Text(Field(data, "tid")),
            Images = images.ValueKind == JsonValueKind.Object ? new GiftImages
            {
                Basic = Text(Field(images, "img_basic")),
                WebP = Text(Field(images, "webp")),
                Gif = Text(Field(images, "gif"))
            } : null
        };
        long giftUid = Number(Field(data, "uid"));
        JsonElement payer = Field(data, "sender_uinfo");
        SenderInfo giftSender = SenderInfo.Read(data, payer, giftUid, Number(Field(data, "wealth_level")));
        FanMedal? badge = FanMedal.Read(Field(data, "medal_info"), payer, giftUid);
        string display = SenderName.Read(Text(Field(data, "uname"))) ?? "";
        string name = SenderName.FromProfile(display, payer, giftUid, giftSender.IsAnonymous);
        return CreateMessage(item, name, giftUid, now, badge, box, giftSender);
    }

    internal static void ReadBatch(JsonElement data, DateTimeOffset now, Action<LiveMessage> publish)
    {
        GiftBroadcast? broadcast = ProtobufPayload.Decode<GiftBroadcast>(Text(Field(data, "pb")));
        if (broadcast == null)
        {
            return;
        }

        SenderInfo sender = SenderInfo.ReadProto(data, broadcast.Sender, broadcast.UserId);
        string display = SenderName.Read(broadcast.Nickname) ?? "";
        string name = SenderName.FromProfile(display, broadcast.Sender, broadcast.UserId, sender.IsAnonymous);
        FanMedal? medal = broadcast.Sender?.Medal?.Read() ?? broadcast.Medal?.Read();
        foreach (GiftItem item in broadcast.Gifts)
        {
            LiveMessage? message = CreateMessage(
                item, name, broadcast.UserId, now, medal, broadcast.Box, sender);
            if (message != null)
            {
                publish(message);
            }
        }
    }

    private static LiveMessage? CreateMessage(
        GiftItem item,
        string nickname,
        long uid,
        DateTimeOffset now,
        FanMedal? medal,
        BlindBox? box,
        SenderInfo sender)
    {
        if (item.Name?.Trim() is not { Length: > 0 and <= 128 } label
            || item.Count is <= 0 or > int.MaxValue)
        {
            return null;
        }

        string? id = OpaqueId("gift", item.Transaction);
        // total_coin 可能受折扣或盲盒影响。礼物显示标价合计，盲盒只显示每盒标价。
        bool gold = item.CoinType == "gold";
        decimal price = gold && item.UnitPrice > 0 ? item.UnitPrice / 1000m * item.Count : 0;
        string? boxName = box?.Name?.Trim() is { Length: > 0 and <= 128 } title && !title.Any(char.IsControl)
            ? title
            : null;
        (string? thumbnail, string? animation) = item.Images?.Resolve() ?? default;
        return new(MessageKind.Gift, nickname, label, SentAt(item.Timestamp, now), id,
            (int)item.Count, price, uid)
        {
            IsAnonymous = sender.IsAnonymous,
            WealthLevel = sender.WealthLevel,
            Medal = sender.IsAnonymous ? null : medal,
            GiftIconUrl = thumbnail,
            GiftAnimationUrl = animation,
            BoxName = boxName,
            BoxUnitPrice = gold && boxName != null && box is { UnitPrice: > 0 } ? box.UnitPrice / 1000m : null
        };
    }
}
