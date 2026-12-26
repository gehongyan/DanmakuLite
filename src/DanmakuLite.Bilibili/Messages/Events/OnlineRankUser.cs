using ProtoBuf;

namespace DanmakuLite.Bilibili.Messages.Events;

[ProtoContract]
internal sealed class OnlineRankUser
{
    [ProtoMember(4)] public string? Name { get; set; }
    [ProtoMember(5)] public uint Rank { get; set; }
    [ProtoMember(7)] public bool IsMystery { get; set; }
}
