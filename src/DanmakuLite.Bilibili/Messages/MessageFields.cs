using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace DanmakuLite.Bilibili.Messages;

internal static class MessageFields
{
    internal static string Name(string? value) =>
        value?.Trim() is { Length: > 0 and <= 96 } name ? name : "";

    internal static DateTimeOffset SentAt(long stamp, DateTimeOffset now)
    {
        if (stamp <= 0)
        {
            return now;
        }

        if (stamp < 10_000_000_000)
        {
            stamp *= 1000;
        }

        return stamp >= now.ToUnixTimeMilliseconds() ? now : DateTimeOffset.FromUnixTimeMilliseconds(stamp);
    }

    // 支付流水等字段只用于本地短期去重，消息对象不保留原始值。
    internal static string? OpaqueId(string prefix, string? value) =>
        value is { Length: > 0 and <= 256 } && value != "0"
            ? prefix + "-" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)).AsSpan(0, 12))
            : null;

    internal static JsonElement At(JsonElement value, int index) =>
        value.ValueKind == JsonValueKind.Array && value.GetArrayLength() > index ? value[index] : default;

    internal static string? Text(JsonElement value) =>
        value.ValueKind == JsonValueKind.String ? value.GetString()?.Trim() : null;

    internal static long Number(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Number when value.TryGetInt64(out long number) => number,
        JsonValueKind.String when long.TryParse(value.GetString(), out long number) => number,
        _ => 0
    };
}
