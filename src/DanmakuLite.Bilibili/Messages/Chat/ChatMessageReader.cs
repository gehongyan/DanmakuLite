using System.Text.Json;
using DanmakuLite.Bilibili.Messages.Senders;
using static DanmakuLite.Bilibili.Api.ApiFields;
using static DanmakuLite.Bilibili.Messages.MessageFields;

namespace DanmakuLite.Bilibili.Messages.Chat;

internal static class ChatMessageReader
{
    internal static LiveMessage? Read(JsonElement packet, DateTimeOffset now, bool mirrored)
    {
        JsonElement info = Field(packet, "info");
        if (Text(At(info, 1)) is not { Length: > 0 and <= 512 } body)
        {
            return null;
        }

        JsonElement metadata = At(info, 0);
        JsonElement sender = At(info, 2);
        long uid = Number(At(sender, 0));
        string? nickname = Text(At(sender, 1));
        JsonElement details = At(metadata, 15);
        JsonElement user = Field(details, "user");
        // info[16][0] 是荣耀等级，info[4][0] 是用户经验等级。
        SenderInfo identity = SenderInfo.Read(details, user, uid, Number(At(At(info, 16), 0)));

        // 优先沿用平台展示名。仅在本人公开资料与 uid 匹配时补齐缺失昵称。
        if (string.IsNullOrEmpty(nickname) && uid > 0)
        {
            JsonElement profile = Field(user, "base");
            if (!identity.IsAnonymous && Number(Field(user, "uid")) == uid
                && Field(user, "anon").ValueKind is JsonValueKind.Null or JsonValueKind.Undefined
                && Field(profile, "is_mystery").ValueKind == JsonValueKind.False)
            {
                nickname = Text(Field(profile, "name"));
            }
        }

        JsonElement emote = At(metadata, 13);
        bool standalone = Text(Field(emote, "emoticon_unique")) is { Length: > 0 };
        if (standalone && !(body.StartsWith('[') && body.EndsWith(']')))
        {
            body = $"[{body}]";
        }

        string? id = ChatId(Field(packet, "msg_id")) ?? ChatId(Field(details, "id_str"));
        int guardLevel = identity.ReadGuardLevel(user, uid, Number(At(info, 7)));
        IReadOnlyList<ChatEmoticon>? emoticons = ChatEmoticon.Read(body, emote, details);
        bool emoticonOnly = standalone || ChatEmoticon.CoversBody(body, emoticons);
        string name = SenderName.FromProfile(SenderName.Read(nickname) ?? "", user, uid, identity.IsAnonymous);
        return new(MessageKind.Chat, name, body, SentAt(Number(At(metadata, 4)), now), id, UserId: uid)
        {
            Event = mirrored ? LiveEventKind.Mirror : (guardLevel > 0, emoticonOnly) switch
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
            Decoration = uid > 0 && !identity.IsAnonymous ? ChatDecoration.Read(info) : null,
            Medal = identity.IsAnonymous ? null : FanMedal.Read(At(info, 3), user, uid)
        };
    }

    internal static LiveMessage? ReadRecall(JsonElement data, DateTimeOffset now)
    {
        // target_id 是用户标识，不能用它猜要删除的消息或清空用户历史。
        string? messageId = ChatId(Field(data, "msg_id"));
        long target = Number(Field(data, "target_id"));
        if (target <= 0 && messageId == null && Number(Field(data, "recall_type")) <= 0)
        {
            return null;
        }

        return new(MessageKind.ChatRecall, "", "", now, messageId, UserId: target);
    }

    private static string? ChatId(JsonElement value)
    {
        string? key = Text(value) ?? (Number(value) > 0 ? value.GetRawText() : null);
        return key is { Length: > 0 and <= 256 } && key != "0" ? $"chat-{key}" : null;
    }
}
