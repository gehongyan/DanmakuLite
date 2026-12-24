using ProtoBuf;

namespace DanmakuLite.Bilibili.Messages.Gifts;

[ProtoContract]
internal sealed class SenderMedal
{
    [ProtoMember(1)] public string? Name { get; set; }
    [ProtoMember(2)] public long Level { get; set; }
    [ProtoMember(3)] public long Start { get; set; }
    [ProtoMember(4)] public long End { get; set; }
    [ProtoMember(5)] public long Border { get; set; }
    [ProtoMember(11)] public long GuardLevel { get; set; }
    [ProtoMember(13)] public string? GuardIcon { get; set; }
    [ProtoMember(15)] public string? ColorStart { get; set; }
    [ProtoMember(16)] public string? ColorEnd { get; set; }
    [ProtoMember(17)] public string? ColorBorder { get; set; }
    [ProtoMember(18)] public string? ColorText { get; set; }
    [ProtoMember(19)] public string? ColorLevel { get; set; }

    internal FanMedal? Read() => FanMedal.Create(Name, Level, GuardLevel, GuardIcon,
        Start, End, Border, ColorStart, ColorEnd, ColorBorder, ColorText, ColorLevel);
}
