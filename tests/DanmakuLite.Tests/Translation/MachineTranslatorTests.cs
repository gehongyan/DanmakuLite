using System.Net;
using System.Net.Http;
using DanmakuLite.Translation;

namespace DanmakuLite.Tests.Translation;

public sealed class MachineTranslatorTests
{
    private static readonly TranslationOptions Baidu = new(TranslationMode.Baidu, "自动检测", "简体中文",
        "https://example.invalid/other-provider", "private-model", "123456789");
    private static readonly TranslationOptions Google = Baidu with { Mode = TranslationMode.Google };

    [Theory]
    [InlineData("自动检测", "简体中文", "auto", "zh")]
    [InlineData("日语", "粤语", "jp", "yue")]
    [InlineData("韩语", "繁体中文", "kor", "cht")]
    [InlineData("粤语", "英语", "yue", "en")]
    public async Task BaiduSignsRawSubtitlesBeforeEncodingTheForm(string source, string target, string from, string to)
    {
        const string text = "花 + 星星 & 😀\nA=3%";
        const string secret = "baidu-secret";
        TranslationHandler handler = new("""{"trans_result":[{"dst":"第一句"},{"dst":"第二句"}]}""");
        using HttpClient http = new(handler);
        TranslationOptions options = Baidu with { Source = source, Target = target };
        string translated = await new CaptionTranslator(http).TranslateAsync(options, secret, text, default);
        Assert.Equal("第一句 第二句", translated);
        Assert.Equal("https://fanyi-api.baidu.com/api/trans/vip/translate", handler.Endpoint?.AbsoluteUri);
        Assert.Null(handler.Authorization);
        Assert.Null(handler.GoogleKey);
        Assert.DoesNotContain(secret, handler.Form);
        Assert.NotNull(handler.Form);
        Dictionary<string, string> form = handler.Form.Split('&').Select(field => field.Split('=', 2))
            .ToDictionary(field => field[0], field => WebUtility.UrlDecode(field[1]));
        Assert.Equal(6, form.Count);
        Assert.Equal(Baidu.BaiduAppId, form["appid"]);
        Assert.Equal(text, form["q"]);
        Assert.Equal(from, form["from"]);
        Assert.Equal(to, form["to"]);
        Assert.Matches("^[0-9]+$", form["salt"]);
        Assert.Equal(BaiduSignature.Compute("123456789", text, form["salt"], secret), form["sign"]);
    }

    [Fact]
    public void BaiduSignatureMatchesFixedRawUtf8Sample()
    {
        string signature = BaiduSignature.Compute("123456789", "花 + 星星 & 😀\nA=3%", "1234567890", "baidu-secret");
        Assert.Equal("fe5fd0aaa17046c94e102048b36a0e85", signature);
    }

    [Theory]
    [InlineData(256, "ac66970e85dcce31723858f0e856e06a")]
    [InlineData(257, "e03d599de6843dc03e2047aa39b4dc84")]
    [InlineData(6000, "f24e31158a502535bf0d4b8085e88abf")]
    public void BaiduSignatureCoversTheEntireTextAcrossBufferSizes(int length, string expected)
    {
        string signature = BaiduSignature.Compute("123456789", new string('a', length), "1234567890", "baidu-secret");
        Assert.Equal(expected, signature);
    }

    [Theory]
    [InlineData("自动检测", "简体中文", null, "zh-CN")]
    [InlineData("英语", "繁体中文", "en", "zh-TW")]
    [InlineData("日语", "韩语", "ja", "ko")]
    [InlineData("韩语", "日语", "ko", "ja")]
    public async Task GoogleSendsPlainTextJsonAndOnlyTheDedicatedKeyHeader(string source, string target,
        string? sourceCode, string targetCode)
    {
        TranslationHandler handler = new("""{"data":{"translations":[{"translatedText":"A &amp; B"}]}}""");
        using HttpClient http = new(handler);
        TranslationOptions options = Google with { Source = source, Target = target };
        string result = await new CaptionTranslator(http).TranslateAsync(options, "google-key", "字幕", default);
        Assert.Equal("A & B", result);
        Assert.Equal("https://translation.googleapis.com/language/translate/v2", handler.Endpoint?.AbsoluteUri);
        Assert.Equal("google-key", handler.GoogleKey);
        Assert.Null(handler.Authorization);
        Assert.False(http.DefaultRequestHeaders.Contains("X-Goog-Api-Key"));
        Assert.Equal("text", handler.Body.GetProperty("format").GetString());
        Assert.Equal("字幕", Assert.Single(handler.Body.GetProperty("q").EnumerateArray()).GetString());
        Assert.Equal(targetCode, handler.Body.GetProperty("target").GetString());
        if (sourceCode == null)
        {
            Assert.False(handler.Body.TryGetProperty("source", out _));
        }
        else
        {
            Assert.Equal(sourceCode, handler.Body.GetProperty("source").GetString());
        }

        Assert.DoesNotContain("google-key", handler.Body.GetRawText());
        Assert.DoesNotContain("private-model", handler.Body.GetRawText());
        Assert.DoesNotContain(Baidu.BaiduAppId, handler.Body.GetRawText());
    }

    [Fact]
    public async Task InvalidCredentialsUnsupportedLanguagesAndExcessiveLengthSendNothing()
    {
        TranslationHandler handler = new("");
        using HttpClient http = new(handler);
        CaptionTranslator service = new(http);
        foreach ((TranslationOptions? options, string? key, string? text) in new[]
        {
            (Baidu, "", "hello"), (Google, "bad\nkey", "hello"), (Baidu with { BaiduAppId = "abc" }, "key", "hello"),
            (Google with { Source = "粤语" }, "key", "hello"), (Google with { Target = "粤语" }, "key", "hello"),
            (Baidu with { Target = "无效" }, "key", "hello"), (Baidu, "key", new string('花', 2001))
        })
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                service.TranslateAsync(options, key, text, default));
        }

        Assert.Null(handler.Endpoint);
    }

    [Theory]
    [InlineData(true, """{"error_code":"54001","error_msg":"private"}""")]
    [InlineData(true, """{"error_code":54003,"error_msg":"private"}""")]
    [InlineData(true, """{"trans_result":[{"dst":"private"},{"src":"bad"}]}""")]
    [InlineData(false, """{"error":{"message":"private"}}""")]
    [InlineData(false, """{"data":{"translations":[]}}""")]
    public async Task InvalidMachineResponsesKeepProviderDetailsPrivate(bool baidu, string content)
    {
        using HttpClient http = new(new TranslationHandler(content));
        InvalidOperationException error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new CaptionTranslator(http).TranslateAsync(baidu ? Baidu : Google, "private-key", "hello", default));
        Assert.DoesNotContain("private", error.Message);
    }
}
