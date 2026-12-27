using ProtoBuf;

namespace DanmakuLite.Bilibili.Messages.Senders;

[ProtoContract]
internal sealed class SenderWealth
{
    [ProtoMember(1)] public long Level { get; set; }
}
