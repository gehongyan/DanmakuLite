using DanmakuLite.Bilibili.Messages.Senders;
using ProtoBuf;

namespace DanmakuLite.Bilibili.Messages.Interactions;

// INTERACT_WORD_V2 的 data.pb。展示名打码或匿名时不从个人资料补全。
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
