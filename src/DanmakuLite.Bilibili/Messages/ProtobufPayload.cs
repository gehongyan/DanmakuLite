using ProtoBuf;

namespace DanmakuLite.Bilibili.Messages;

internal static class ProtobufPayload
{
    private const int MaxEncodedLength = 128 * 1024;

    internal static T? Decode<T>(string? encoded) where T : class
    {
        if (encoded is not { Length: > 0 and <= MaxEncodedLength })
        {
            return null;
        }

        try
        {
            return Serializer.Deserialize<T>(Convert.FromBase64String(encoded).AsSpan());
        }
        catch (Exception error) when (error is FormatException or IOException or ProtoException
            or OverflowException or ArgumentException or InvalidOperationException)
        {
            // 限定到单条载荷，损坏的礼物、互动或榜单不影响同包后续消息。
            return null;
        }
    }
}
