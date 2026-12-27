using System.Text.Json;
using static DanmakuLite.Translation.TranslationJson;

namespace DanmakuLite.Translation;

// 单次查询的字节、页数和模型数量上限对整个目录生效，不能按页重置。
internal sealed class TranslationModelCatalog(Uri endpoint, bool local)
{
    private const int MaxCatalogBytes = 8 * 1024 * 1024;
    private const int MaxCatalogPages = 32;
    private const int MaxModelCount = 50_000;

    private readonly HashSet<string> _names = new(StringComparer.Ordinal);
    private readonly HashSet<string> _cursors = new(StringComparer.Ordinal);

    internal int RemainingBytes { get; private set; } = MaxCatalogBytes;
    internal IReadOnlyList<string> SortedNames() => _names.Order(StringComparer.Ordinal).ToArray();

    internal Uri? ReadPage(byte[] bytes, CancellationToken ct)
    {
        RemainingBytes -= bytes.Length;
        using JsonDocument page = Parse(bytes);
        JsonElement root = page.RootElement;
        CollectModels(root, ct);
        if (local || Field(root, "has_more").ValueKind != JsonValueKind.True)
        {
            return null;
        }

        // 只接受游标，下一页仍使用用户指定的主机和路径。
        JsonElement last = Field(root, "last_id");
        if (RemainingBytes <= 0 || _cursors.Count + 1 >= MaxCatalogPages
            || last.ValueKind != JsonValueKind.String || last.GetString() is not { Length: > 0 and <= 256 } cursor
            || !_cursors.Add(cursor))
        {
            throw InvalidReply();
        }

        return new Uri(endpoint.AbsoluteUri + "?after=" + Uri.EscapeDataString(cursor));
    }

    private void CollectModels(JsonElement root, CancellationToken ct)
    {
        if (Field(root, "error").ValueKind is not (JsonValueKind.Undefined or JsonValueKind.Null))
        {
            throw InvalidReply();
        }

        JsonElement rows = root.ValueKind == JsonValueKind.Array ? root : Field(root, local ? "models" : "data");
        if (rows.ValueKind != JsonValueKind.Array)
        {
            throw InvalidReply();
        }

        foreach (JsonElement row in rows.EnumerateArray())
        {
            ct.ThrowIfCancellationRequested();
            JsonElement name = row.ValueKind == JsonValueKind.String ? row : Field(row, local ? "name" : "id");
            if (local && name.ValueKind != JsonValueKind.String)
            {
                name = Field(row, "model");
            }

            if (name.ValueKind != JsonValueKind.String
                || name.GetString()?.Trim() is not { Length: > 0 and <= 256 } id
                || id.Any(char.IsControl))
            {
                continue;
            }

            _names.Add(id);
            if (_names.Count > MaxModelCount)
            {
                throw InvalidReply();
            }
        }
    }
}
