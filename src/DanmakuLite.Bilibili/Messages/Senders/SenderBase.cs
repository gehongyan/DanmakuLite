using ProtoBuf;

namespace DanmakuLite.Bilibili.Messages.Senders;

[ProtoContract]
internal sealed class SenderBase
{
    [ProtoMember(1)] public string? Name { get; set; }
    [ProtoMember(4)] public bool IsMystery { get; set; }
}
