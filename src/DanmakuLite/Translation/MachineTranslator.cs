using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace DanmakuLite.Translation;

internal static class MachineTranslator
{
    private const string BaiduUrl = "https://fanyi-api.baidu.com/api/trans/vip/translate";
    private const string GoogleUrl = "https://translation.googleapis.com/language/translate/v2";

    internal static HttpRequestMessage CreateRequest(TranslationOptions options, string? apiKey, string text)
    {
        if (!TranslationValidation.IsKey(apiKey))
        {
            throw new InvalidOperationException("请填写当前翻译服务的有效密钥。");
        }

        bool baidu = options.Mode == TranslationMode.Baidu;
        string source = Code(options.Source.Trim(), baidu);
        string target = Code(options.Target.Trim(), baidu);
        if (baidu)
        {
            string appId = options.BaiduAppId;
            if (!TranslationValidation.IsBaiduAppId(appId))
            {
                throw new InvalidOperationException("请填写数字格式的百度翻译 APP ID。");
            }

            if (Encoding.UTF8.GetByteCount(text) > 6000)
            {
                throw new InvalidOperationException("字幕超过百度翻译的单次长度限制。");
            }
            // 百度通用翻译要求对未经过表单编码的原文计算签名，密钥不随请求发送。
            string salt = RandomNumberGenerator.GetInt32(1, int.MaxValue).ToString(CultureInfo.InvariantCulture);
            string sign = Convert.ToHexStringLower(MD5.HashData(Encoding.UTF8.GetBytes(appId + text + salt + apiKey)));
            return new HttpRequestMessage(HttpMethod.Post, BaiduUrl)
            {
                Content = new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["q"] = text,
                    ["from"] = source,
                    ["to"] = target,
                    ["appid"] = appId,
                    ["salt"] = salt,
                    ["sign"] = sign
                })
            };
        }

        if (options.Mode != TranslationMode.Google)
        {
            throw new InvalidOperationException("翻译服务无效。");
        }
        // Google Basic v2 在省略 source 时自动检测语种。密钥仅放在当前请求的头中。
        HttpRequestMessage request = new(HttpMethod.Post, GoogleUrl)
        {
            Content = source == "auto"
                ? JsonContent.Create(new { q = new[] { text }, target, format = "text" })
                : JsonContent.Create(new { q = new[] { text }, source, target, format = "text" })
        };
        request.Headers.Add("X-Goog-Api-Key", apiKey);
        return request;
    }

    private static string Code(string language, bool baidu) => language switch
    {
        "自动检测" => "auto",
        "中文" or "简体中文" => baidu ? "zh" : "zh-CN",
        "繁体中文" => baidu ? "cht" : "zh-TW",
        "英语" => "en",
        "日语" => baidu ? "jp" : "ja",
        "韩语" => baidu ? "kor" : "ko",
        "粤语" when baidu => "yue",
        "粤语" => throw new InvalidOperationException("Google 翻译暂不支持粤语，请选择其他语种。"),
        _ => throw new InvalidOperationException("当前翻译服务不支持所选语种。")
    };

    internal static string? ReadResponse(TranslationMode mode, JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        if (mode == TranslationMode.Google)
        {
            if (!root.TryGetProperty("data", out JsonElement data) || data.ValueKind != JsonValueKind.Object
                || !data.TryGetProperty("translations", out JsonElement items) || items.ValueKind != JsonValueKind.Array
                || items.GetArrayLength() != 1 || items[0].ValueKind != JsonValueKind.Object
                || !items[0].TryGetProperty("translatedText", out JsonElement text)
                || text.ValueKind != JsonValueKind.String)
            {
                return null;
            }

            return WebUtility.HtmlDecode(text.GetString());
        }
        if (root.TryGetProperty("error_code", out JsonElement error))
        {
            throw new InvalidOperationException(error.ToString() switch
            {
                "52003" or "54001" or "58000" or "90107" => "百度翻译认证失败，请检查 APP ID、密钥和服务权限。",
                "54003" or "54005" => "百度翻译请求过于频繁，请稍后重试。",
                "54004" => "百度翻译余额不足，请检查服务额度。",
                "58001" => "百度翻译不支持当前语言组合。",
                _ => "百度翻译请求失败，请检查服务设置。"
            });
        }

        if (!root.TryGetProperty("trans_result", out JsonElement result) || result.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        List<string> lines = new();
        foreach (JsonElement row in result.EnumerateArray())
        {
            if (row.ValueKind != JsonValueKind.Object || !row.TryGetProperty("dst", out JsonElement dst)
                || dst.ValueKind != JsonValueKind.String)
            {
                return null;
            }

            string? translation = dst.GetString();
            if (string.IsNullOrWhiteSpace(translation))
            {
                return null;
            }

            lines.Add(translation);
        }
        return string.Join(" ", lines);
    }
}
