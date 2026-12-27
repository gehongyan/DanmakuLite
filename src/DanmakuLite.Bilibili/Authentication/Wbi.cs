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
    private readonly TimeProvider _clock;
    private readonly DateTimeOffset _fetchedAt;

    private static ReadOnlySpan<byte> Order =>
        [
            46, 47, 18, 2, 53, 8, 23, 32, 15, 50, 10, 31, 58, 3, 45, 35,
            27, 43, 5, 49, 33, 9, 42, 19, 29, 28, 14, 39, 12, 38, 41, 13
        ];

    internal Wbi(JsonElement profile, TimeProvider clock)
    {
        JsonElement images = Field(profile, "wbi_img");
        string names = ImageKey("img_url") + ImageKey("sub_url");
        StringBuilder key = new(Order.Length);
        foreach (byte i in Order)
        {
            key.Append(names[i]);
        }

        _key = key.ToString();
        _clock = clock;
        _fetchedAt = clock.GetUtcNow();

        string ImageKey(string field)
        {
            if (Uri.TryCreate(Text(images, field), UriKind.Absolute, out Uri? uri)
                && Path.GetFileNameWithoutExtension(uri.AbsolutePath) is { Length: 32 } value)
            {
                return value;
            }

            throw new BilibiliException(-1, "未取得 B 站签名参数，请稍后再试。");
        }
    }

    internal bool IsFresh()
    {
        TimeSpan age = _clock.GetUtcNow() - _fetchedAt;
        return age >= TimeSpan.Zero && age < TimeSpan.FromMinutes(10);
    }

    internal string Sign(params ReadOnlySpan<(string Name, string Value)> parameters) => Sign(out _, parameters);

    // WBI 只签名查询参数。发送弹幕时请求体中的 rnd 必须与查询参数 wts 使用同一时间。
    internal string Sign(out long timestamp, params ReadOnlySpan<(string Name, string Value)> parameters)
    {
        timestamp = _clock.GetUtcNow().ToUnixTimeSeconds();
        SortedDictionary<string, string> sorted = new(StringComparer.Ordinal)
        {
            ["wts"] = timestamp.ToString(CultureInfo.InvariantCulture)
        };
        foreach ((string? name, string? value) in parameters)
        {
            if (name is "wts" or "w_rid")
            {
                continue;
            }

            sorted.Add(name, value);
        }

        string query = string.Join("&", sorted.Select(pair =>
            $"{Uri.EscapeDataString(pair.Key)}={EncodeValue(pair.Value)}"));
        byte[] digest = MD5.HashData(Encoding.UTF8.GetBytes(query + _key));
        return $"{query}&w_rid={Convert.ToHexStringLower(digest)}";
    }

    private static string EncodeValue(string value) =>
        Uri.EscapeDataString(value.Replace("!", "").Replace("'", "").Replace("(", "").Replace(")", "")
            .Replace("*", ""));
}
