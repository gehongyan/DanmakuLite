using ProtoBuf;

namespace DanmakuLite.Bilibili.Messages.Gifts;

[ProtoContract]
internal sealed class BlindBox
{
    [ProtoMember(3)]
    public string? Name { get; set; }

    [ProtoMember(6)]
    public long UnitPrice { get; set; }
}
