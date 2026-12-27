using System.Text.Json;
using DanmakuLite.Bilibili.Messages.Chat;
using DanmakuLite.Bilibili.Messages.Events;
using DanmakuLite.Bilibili.Messages.Gifts;
using DanmakuLite.Bilibili.Messages.Interactions;
using static DanmakuLite.Bilibili.Api.ApiFields;
using static DanmakuLite.Bilibili.Messages.MessageFields;

namespace DanmakuLite.Bilibili.Messages;

internal static class LiveMessageReader
{
    internal static string? Read(JsonElement packet, DateTimeOffset now, Action<LiveMessage> publish)
    {
        if (Field(packet, "cmd").ValueKind != JsonValueKind.String)
        {
            packet = Field(packet, "msg");
        }

        string? command = Text(Field(packet, "cmd"));
        if (command == null)
        {
            return null;
        }

        int suffix = command.IndexOf(':');
        if (suffix >= 0)
        {
            command = command[..suffix];
        }

        switch (command)
        {
            case "DANMU_MSG" or "DANMU_MSG_MIRROR":
                if (ChatMessageReader.Read(packet, now, command == "DANMU_MSG_MIRROR") is { } chat)
                {
                    publish(chat);
                }

                break;
            case "RECALL_DANMU_MSG":
                if (ChatMessageReader.ReadRecall(Field(packet, "data"), now) is { } recall)
                {
                    publish(recall);
                }

                break;
            case "SEND_GIFT":
                if (GiftReader.Read(Field(packet, "data"), now) is { } gift)
                {
                    publish(gift);
                }

                break;
            case "SEND_GIFT_V2":
                GiftReader.ReadBatch(Field(packet, "data"), now, publish);
                break;
            case "SUPER_CHAT_MESSAGE":
                if (SuperChatReader.Read(Field(packet, "data"), now) is { } superChat)
                {
                    publish(superChat);
                }

                break;
            case "SUPER_CHAT_MESSAGE_DELETE":
                SuperChatReader.ReadDeletions(Field(packet, "data"), now, publish);
                break;
            case "INTERACT_WORD" or "INTERACT_WORD_V2" or "ENTRY_EFFECT" or "ENTRY_EFFECT_MUST_RECEIVE"
                or "USER_TOAST_MSG" or "USER_TOAST_MSG_V2" or "GUARD_BUY" or "LIKE_INFO_V3_CLICK" or "USER_VIRTUAL_MVP":
                InteractionReader.Read(command, packet, now, publish);
                break;
            // 连击和日语翻译各有对应的原始消息，避免重复展示。
            case "COMBO_SEND" or "SUPER_CHAT_MESSAGE_JPN":
                break;
            default:
                RoomEventReader.Read(command, packet, now, publish);
                break;
        }

        return command;
    }
}
