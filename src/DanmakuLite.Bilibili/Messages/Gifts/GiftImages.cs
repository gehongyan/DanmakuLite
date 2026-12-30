using DanmakuLite.Bilibili.Api;
using ProtoBuf;

namespace DanmakuLite.Bilibili.Messages.Gifts;

[ProtoContract]
internal sealed class GiftImages
{
    [ProtoMember(1)] public string? Basic { get; set; }
    [ProtoMember(2)] public string? WebP { get; set; }
    [ProtoMember(5)] public string? Gif { get; set; }

    // GiftMaterialSnapShot.webp 对应网页使用的礼物动画，旧消息也可能提供 GIF。
    internal (string? Thumbnail, string? Animation) Resolve()
    {
        string? basic = ApiFields.ImageUrl(Basic ?? "");
        string? animation = ApiFields.ImageUrl(WebP ?? "") ?? ApiFields.ImageUrl(Gif ?? "");
        if (animation == null && basic != null && (basic.EndsWith(".gif", StringComparison.OrdinalIgnoreCase)
            || basic.EndsWith(".webp", StringComparison.OrdinalIgnoreCase)))
        {
            animation = basic;
        }
        return (basic ?? animation, animation);
    }
}
