using ProtoBuf;

namespace DanmakuLite.Bilibili.Messages.Senders;

[ProtoContract]
internal sealed class SenderBase
{
    [ProtoMember(4)] public bool IsMystery { get; set; }
}
