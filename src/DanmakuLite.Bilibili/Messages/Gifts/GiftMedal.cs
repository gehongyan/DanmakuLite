using ProtoBuf;

namespace DanmakuLite.Bilibili.Messages.Gifts;

// 旧版礼物牌子的字段编号与 sender_uinfo.medal 不同。
[ProtoContract]
internal sealed class GiftMedal
{
    [ProtoMember(5)] public long Level { get; set; }
    [ProtoMember(6)] public string? Name { get; set; }
    [ProtoMember(8)] public long ColorStart { get; set; }
    [ProtoMember(9)] public long ColorEnd { get; set; }
    [ProtoMember(10)] public long ColorBorder { get; set; }
    [ProtoMember(12)] public long GuardLevel { get; set; }

    internal FanMedal? Read() => FanMedal.Create(Name, Level, GuardLevel, start: ColorStart,
        end: ColorEnd, border: ColorBorder);
}
