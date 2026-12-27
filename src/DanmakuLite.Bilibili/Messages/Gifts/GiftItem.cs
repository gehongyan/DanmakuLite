using ProtoBuf;

namespace DanmakuLite.Bilibili.Messages.Gifts;

[ProtoContract]
internal sealed class GiftItem
{
    [ProtoMember(2)]
    public string? Name { get; set; }

    [ProtoMember(3)]
    public long Count { get; set; }

    [ProtoMember(5)]
    public long UnitPrice { get; set; }

    [ProtoMember(8)]
    public string? CoinType { get; set; }

    [ProtoMember(9)]
    public string? Transaction { get; set; }

    [ProtoMember(10)]
    public long Timestamp { get; set; }

    [ProtoMember(35)]
    public GiftImages? Images { get; set; }
}
