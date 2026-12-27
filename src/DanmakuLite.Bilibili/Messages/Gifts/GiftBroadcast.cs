using DanmakuLite.Bilibili.Messages.Senders;
using ProtoBuf;

namespace DanmakuLite.Bilibili.Messages.Gifts;

[ProtoContract]
internal sealed class GiftBroadcast
{
    [ProtoMember(1)]
    public long UserId { get; set; }

    [ProtoMember(2)]
    public string? Nickname { get; set; }

    [ProtoMember(8)]
    public GiftMedal? Medal { get; set; }

    [ProtoMember(9)]
    public BlindBox? Box { get; set; }

    // A blind box can produce several different rewards in a single broadcast.
    [ProtoMember(10)]
    public List<GiftItem> Gifts { get; } = [];

    [ProtoMember(15)]
    public SenderProfile? Sender { get; set; }
}
