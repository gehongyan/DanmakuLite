using System.IO;

namespace DanmakuLite.Tests.Shared;

// 自制的两帧纯色色块，帧长依次为 100 ms 和 200 ms，测试无需访问直播间或 CDN。
internal static class GiftSamples
{
    private const string WebP =
        "UklGRsIAAABXRUJQVlA4WAoAAAACAAAAAQAAAQAAQU5JTQYAAAD/////AABBTk1GSAAAAAAAAAAAAAEAAAEAAGQAAAJWUDgg"
        + "MAAAANABAJ0BKgIAAgABQCYloAJ0ugH4AAOwAP7y63/82BXNc+/3/9Lg/S4P0uD/0pAAAEFOTUZGAAAAAAAAAAAAAQAAAQAA"
        + "yAAAAFZQOCAuAAAAlAEAnQEqAgACAAAAJiWgAnS6AAOYAP77VeP/pcH/0uD/6XB/6XB/G7LOG6QAAA==";

    private const string Gif =
        "R0lGODlhAQABAIAAAAAAAP8AACH5BAAKAAAALAAAAAABAAEAAAICRAEAIfkEABQAAAAsAAAAAAEAAQAAAgJMAQA7";

    internal static MemoryStream Open(bool webp) => new(Convert.FromBase64String(webp ? WebP : Gif), writable: false);
}
