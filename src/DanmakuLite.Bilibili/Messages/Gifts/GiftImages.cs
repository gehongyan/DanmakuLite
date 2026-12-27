using DanmakuLite.Bilibili.Api;
using ProtoBuf;

namespace DanmakuLite.Bilibili.Messages.Gifts;

[ProtoContract]
internal sealed class GiftImages
{
    [ProtoMember(1)] public string? Basic { get; set; }
    [ProtoMember(5)] public string? Gif { get; set; }

    // 静态图优先，只有动图时由缩略图控件读取首帧。
    internal string? Read() => ApiFields.ImageUrl(Basic ?? "") ?? ApiFields.ImageUrl(Gif ?? "");
}
