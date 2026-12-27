using ProtoBuf;

namespace DanmakuLite.Bilibili.Messages;

[ProtoContract]
internal sealed class SenderWealth
{
    [ProtoMember(1)] public long Level { get; set; }
}
