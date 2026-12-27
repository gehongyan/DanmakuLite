using System.Text.Json.Nodes;

namespace DanmakuLite.Services.Persistence;

internal static class SettingValue
{
    internal static T? Scalar<T>(this JsonNode? node) where T : struct =>
        node is JsonValue value && value.TryGetValue(out T result) ? result : null;

    internal static string? Text(this JsonNode? node)
    {
        try
        {
            return node is JsonValue value && value.TryGetValue(out string? result) ? result : null;
        }
        catch (InvalidOperationException)
        {
            // 不完整的 UTF-16 转义在读取字符串时才报错。只让对应字段回退。
            return null;
        }
    }
}
