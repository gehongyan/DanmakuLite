using ProtoBuf;

namespace DanmakuLite.Bilibili.Messages.Interactions;

// INTERACT_WORD_V2.fans_medal 的编号与礼物消息不同。
[ProtoContract]
internal sealed class InteractionMedal
{
    [ProtoMember(2)] public long Level { get; set; }
    [ProtoMember(3)] public string? Name { get; set; }
    [ProtoMember(4)] public long Color { get; set; }
    [ProtoMember(5)] public long Start { get; set; }
    [ProtoMember(6)] public long End { get; set; }
    [ProtoMember(7)] public long Border { get; set; }
    [ProtoMember(9)] public long GuardLevel { get; set; }

    internal FanMedal? Read() => FanMedal.Create(Name, Level, GuardLevel,
        start: Start > 0 ? Start : Color, end: End, border: Border);
}
