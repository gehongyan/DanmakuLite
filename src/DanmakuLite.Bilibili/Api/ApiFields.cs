using System.Globalization;
using System.Text.Json;

namespace DanmakuLite.Bilibili.Api;

internal static class ApiFields
{
    internal static JsonElement Field(JsonElement parent, string key) =>
        parent.ValueKind == JsonValueKind.Object && parent.TryGetProperty(key, out JsonElement value) ? value : default;

    internal static string Text(JsonElement parent, string key) =>
        Field(parent, key) is { ValueKind: JsonValueKind.String } field ? field.GetString() ?? "" : "";

    internal static long? Number(JsonElement parent, string key)
    {
        JsonElement field = Field(parent, key);
        if (field.ValueKind == JsonValueKind.Number && field.TryGetInt64(out long number))
        {
            return number;
        }

        if (field.ValueKind == JsonValueKind.String
            && long.TryParse(field.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out number))
        {
            return number;
        }

        return null;
    }

    internal static string? Avatar(JsonElement parent) => ImageUrl(Text(parent, "face"));

    internal static string? ImageUrl(string url)
    {
        if (url.Length is 0 or > 2048)
        {
            return null;
        }

        if (url.StartsWith("//", StringComparison.Ordinal))
        {
            url = "https:" + url;
        }

        return Uri.TryCreate(url, UriKind.Absolute, out Uri? uri)
               && uri.Scheme is "https" or "http" && uri.IsDefaultPort && uri.UserInfo.Length == 0
               && (uri.Host.EndsWith(".hdslb.com", StringComparison.OrdinalIgnoreCase)
                || uri.Host.EndsWith(".biliimg.com", StringComparison.OrdinalIgnoreCase))
            ? "https://" + uri.Host + uri.AbsolutePath
            : null;
    }
}
