using ProtoBuf;

namespace DanmakuLite.Bilibili.Messages.Events;

[ProtoContract]
internal sealed class OnlineRankBroadcast
{
    [ProtoMember(1)] public string? Type { get; set; }
    [ProtoMember(3)] public List<OnlineRankUser> Users { get; } = [];
}
