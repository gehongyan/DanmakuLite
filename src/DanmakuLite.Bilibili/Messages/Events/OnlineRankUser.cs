using DanmakuLite.Bilibili.Messages.Senders;
using ProtoBuf;

namespace DanmakuLite.Bilibili.Messages.Events;

[ProtoContract]
internal sealed class OnlineRankUser
{
    [ProtoMember(1)] public long UserId { get; set; }
    [ProtoMember(3)] public string? Score { get; set; }
    [ProtoMember(4)] public string? Name { get; set; }
    [ProtoMember(5)] public uint Rank { get; set; }
    [ProtoMember(7)] public bool IsMystery { get; set; }
    [ProtoMember(8)] public SenderProfile? Profile { get; set; }
}
