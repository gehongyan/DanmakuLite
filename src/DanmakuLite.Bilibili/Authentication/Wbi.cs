using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using DanmakuLite.Bilibili.Api;
using static DanmakuLite.Bilibili.Api.ApiFields;

namespace DanmakuLite.Bilibili.Authentication;

internal sealed class Wbi
{
    private readonly string _key;
    private readonly DateTimeOffset _fetchedAt;

    private static ReadOnlySpan<byte> Order =>
        [46, 47, 18, 2, 53, 8, 23, 32, 15, 50, 10, 31, 58, 3, 45, 35, 27, 43, 5, 49, 33, 9, 42, 19, 29, 28, 14, 39, 12, 38, 41, 13];

    internal Wbi(JsonElement profile, DateTimeOffset fetchedAt)
    {
        var images = Field(profile, "wbi_img");
        var names = ImageKey("img_url") + ImageKey("sub_url");
        var key = new StringBuilder(Order.Length);
        foreach (var i in Order) key.Append(names[i]);
        _key = key.ToString();
        _fetchedAt = fetchedAt;

        string ImageKey(string field)
        {
            if (Uri.TryCreate(Text(images, field), UriKind.Absolute, out var uri) &&
                Path.GetFileNameWithoutExtension(uri.AbsolutePath) is { Length: 32 } value)
                return value;
            throw new BilibiliException(-1, "未取得 B 站签名参数，请稍后再试。");
        }
    }

    internal bool IsFresh(DateTimeOffset now) =>
        now >= _fetchedAt && now - _fetchedAt < TimeSpan.FromMinutes(10);

    // WBI signs the URL query only. POST bodies and credentials stay out of the URL.
    internal string Sign(long timestamp, params ReadOnlySpan<(string Name, string Value)> parameters)
    {
        var sorted = new SortedDictionary<string, string>(StringComparer.Ordinal)
        {
            ["wts"] = timestamp.ToString(CultureInfo.InvariantCulture)
        };
        foreach (var (name, value) in parameters)
        {
            if (name is "wts" or "w_rid") continue;
            sorted.Add(name, value);
        }

        var query = string.Join("&", sorted.Select(pair =>
            $"{Uri.EscapeDataString(pair.Key)}={EncodeValue(pair.Value)}"));
        var digest = MD5.HashData(Encoding.UTF8.GetBytes(query + _key));
        return $"{query}&w_rid={Convert.ToHexStringLower(digest)}";
    }

    private static string EncodeValue(string value) =>
        Uri.EscapeDataString(value.Replace("!", "").Replace("'", "").Replace("(", "").Replace(")", "").Replace("*", ""));
}
