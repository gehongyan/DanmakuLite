using System.Text.Json;

namespace DanmakuLite.Translation;

internal static class TranslationJson
{
    private static readonly JsonDocumentOptions Options = new()
    {
        MaxDepth = 16,
        AllowDuplicateProperties = false
    };

    internal static JsonDocument Parse(ReadOnlyMemory<byte> data) => JsonDocument.Parse(data, Options);

    internal static JsonElement Field(JsonElement data, string name) =>
        data.ValueKind == JsonValueKind.Object && data.TryGetProperty(name, out JsonElement field) ? field : default;

    internal static InvalidOperationException InvalidReply() => new("翻译服务返回的数据无效或不完整。");
}
