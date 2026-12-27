using DanmakuLite.Bilibili.Messages.Senders;
using ProtoBuf;

namespace DanmakuLite.Bilibili.Messages.Interactions;

// INTERACT_WORD_V2 的 data.pb。只读取消息中的显示名，不从嵌套个人信息恢复打码昵称。
[ProtoContract]
internal sealed class InteractionWord
{
    [ProtoMember(1)] public long UserId { get; set; }
    [ProtoMember(2)] public string? Nickname { get; set; }
    [ProtoMember(5)] public int Type { get; set; }
    [ProtoMember(7)] public long Timestamp { get; set; }
    [ProtoMember(9)] public InteractionMedal? Medal { get; set; }
    [ProtoMember(15)] public long TriggerTime { get; set; }
    [ProtoMember(22)] public SenderProfile? Sender { get; set; }
}
