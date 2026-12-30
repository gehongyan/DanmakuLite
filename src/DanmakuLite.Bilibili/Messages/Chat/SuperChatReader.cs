using System.Text.Json;
using DanmakuLite.Bilibili.Messages.Senders;
using static DanmakuLite.Bilibili.Api.ApiFields;
using static DanmakuLite.Bilibili.Messages.MessageFields;

namespace DanmakuLite.Bilibili.Messages.Chat;

internal static class SuperChatReader
{
    internal static LiveMessage? Read(JsonElement data, DateTimeOffset now)
    {
        long id = Number(Field(data, "id"));
        long price = Number(Field(data, "price"));
        if (id <= 0 || price <= 0 || Text(Field(data, "message")) is not { Length: > 0 and <= 512 } body)
        {
            return null;
        }

        JsonElement sender = Field(data, "user_info");
        long senderId = Number(Field(data, "uid"));
        JsonElement user = Field(data, "uinfo");
        SenderInfo identity = SenderInfo.IsHidden(sender) ? new(true, 0) : SenderInfo.Read(data, user, senderId);
        DateTimeOffset sent = SentAt(Number(Field(data, "start_time")), now);
        string display = SenderName.Read(Text(Field(sender, "uname"))) ?? "";
        string name = SenderName.FromProfile(display, user, senderId, identity.IsAnonymous);

        return new(MessageKind.SuperChat, name, body, sent, $"sc-{id}", Price: price, UserId: senderId)
        {
            IsAnonymous = identity.IsAnonymous,
            WealthLevel = identity.WealthLevel,
            Decoration = senderId > 0 && !identity.IsAnonymous ? ChatDecoration.ReadSuperChat(sender) : null,
            Medal = identity.IsAnonymous ? null : FanMedal.Read(Field(data, "medal_info"), user, senderId)
        };
    }

    internal static void ReadDeletions(JsonElement data, DateTimeOffset now, Action<LiveMessage> publish)
    {
        JsonElement ids = Field(data, "ids");
        if (ids.ValueKind != JsonValueKind.Array)
        {
            return;
        }

        foreach (JsonElement value in ids.EnumerateArray())
        {
            if (Number(value) is > 0 and var removed)
            {
                publish(new(MessageKind.SuperChatDelete, "", "", now, $"sc-{removed}"));
            }
        }
    }
}
