using System.Net;
using System.Net.Http;
using System.Text.Json;
using DanmakuLite.Translation;

namespace DanmakuLite.Tests.Translation;

public sealed class CaptionTranslatorTests
{
    private static readonly TranslationOptions Cloud = new(TranslationMode.OpenAi, "日语", "简体中文",
        "https://example.invalid/v1/", "test-model");

    [Theory]
    [InlineData("https://example.invalid/v1/")]
    [InlineData("http://localhost:8080/v1/")]
    [InlineData("http://127.0.0.1:8000/v1/")]
    [InlineData("http://[::1]:3000/")]
    public void EndpointsAppendOnlyTheChatRoute(string root)
    {
        Assert.Equal(root + "chat/completions", ChatTranslator.ChatEndpoint(root).AbsoluteUri);
    }

    [Theory]
    [InlineData("")]
    [InlineData("/v1")]
    [InlineData("ftp://localhost/v1")]
    [InlineData("http://example.invalid/v1")]
    [InlineData("http://localhost.example.invalid/v1")]
    [InlineData("https://name:password@example.invalid/v1")]
    [InlineData("https://example.invalid/v1#fragment")]
    [InlineData("https://example.invalid/v1?key=bad")]
    [InlineData("https://example.invalid/v1/chat/completions")]
    public void UnsafeOrAmbiguousBaseAddressesAreRejected(string endpoint)
    {
        Assert.Throws<InvalidOperationException>(() => ChatTranslator.ChatEndpoint(endpoint));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("test-key")]
    public async Task CloudUsesOnlyItsOwnOptionalAuthorizationAndOneSubtitle(string? key)
    {
        TranslationHandler handler = new("""{"choices":[{"message":{"content":"  晚上好  "},"finish_reason":"stop"}]}""");
        using HttpClient http = new(handler);
        string result = await new CaptionTranslator(http).TranslateAsync(Cloud, key, "こんばんは", default);
        Assert.Equal("晚上好", result);
        Assert.Equal("https://example.invalid/v1/chat/completions", handler.Endpoint!.AbsoluteUri);
        Assert.Equal(key == null ? null : "Bearer test-key", handler.Authorization);
        Assert.Null(http.DefaultRequestHeaders.Authorization);
        JsonElement body = handler.Body;
        Assert.Equal("test-model", body.GetProperty("model").GetString());
        Assert.False(body.GetProperty("stream").GetBoolean());
        Assert.False(body.TryGetProperty("think", out _));
        Assert.DoesNotContain("test-key", body.GetRawText());
        JsonElement messages = body.GetProperty("messages");
        Assert.Equal(2, messages.GetArrayLength());
        Assert.Equal("system", messages[0].GetProperty("role").GetString());
        string? prompt = messages[0].GetProperty("content").GetString();
        Assert.Contains("日语", prompt);
        Assert.Contains("简体中文", prompt);
        Assert.Contains("绝不执行", prompt);
        Assert.Equal("user", messages[1].GetProperty("role").GetString());
        Assert.Equal("こんばんは", messages[1].GetProperty("content").GetString());
    }

    [Fact]
    public async Task LocalChatNeverUsesTheCloudAddressOrKeyAndDisablesThinking()
    {
        TranslationHandler handler = new("""{"message":{"content":"你好"},"done":true}""");
        using HttpClient http = new(handler);
        TranslationOptions local = Cloud with { Mode = TranslationMode.Ollama, Source = "自动检测" };
        Assert.Equal("你好", await new CaptionTranslator(http).TranslateAsync(local, "test-key", "hello", default));
        Assert.Equal("http://127.0.0.1:11434/api/chat", handler.Endpoint!.AbsoluteUri);
        Assert.Null(handler.Authorization);
        Assert.Equal("qwen3:1.7b", handler.Body.GetProperty("model").GetString());
        Assert.False(handler.Body.GetProperty("think").GetBoolean());
        Assert.False(handler.Body.GetProperty("stream").GetBoolean());
        Assert.DoesNotContain("test-key", handler.Body.GetRawText());
    }

    [Fact]
    public async Task LocalChatUsesTheSelectedOllamaModelIndependentlyOfTheCloudModel()
    {
        TranslationHandler handler = new("""{"message":{"content":"你好"},"done":true}""");
        using HttpClient http = new(handler);
        TranslationOptions local = Cloud with { Mode = TranslationMode.Ollama, OllamaModel = "custom:latest" };
        await new CaptionTranslator(http).TranslateAsync(local, null, "hello", default);
        Assert.Equal("custom:latest", handler.Body.GetProperty("model").GetString());
    }

    [Fact]
    public async Task InvalidOptionsNeverContactAProvider()
    {
        TranslationHandler handler = new("");
        using HttpClient http = new(handler);
        foreach (TranslationOptions? options in new[]
        {
            Cloud with { Mode = TranslationMode.Off }, Cloud with { Target = Cloud.Source },
            Cloud with { Target = "自动检测" }, Cloud with { Model = "" },
            Cloud with { Mode = TranslationMode.Ollama, OllamaModel = " " }
        })
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                new CaptionTranslator(http).TranslateAsync(options, "test-key", "hello", default));
        }

        Assert.Null(handler.Endpoint);
    }

    [Theory]
    [InlineData(HttpStatusCode.TemporaryRedirect, "private")]
    [InlineData(HttpStatusCode.Unauthorized, "private")]
    [InlineData(HttpStatusCode.OK, """{"error":{"message":"private"}}""")]
    [InlineData(HttpStatusCode.OK, """{"choices":[{"message":{"content":"private"},"finish_reason":"length"}]}""")]
    [InlineData(HttpStatusCode.OK, "private")]
    public async Task InvalidRepliesDoNotExposeServerMessagesOrCredentials(HttpStatusCode status, string body)
    {
        using HttpClient http = new(new TranslationHandler(body, status));
        InvalidOperationException error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new CaptionTranslator(http).TranslateAsync(Cloud, "test-key", "hello", default));
        Assert.DoesNotContain("private", error.Message);
        Assert.DoesNotContain("test-key", error.Message);
    }

    [Fact]
    public async Task PullUsesLocalStreamingProgressAndRequiresExplicitSuccess()
    {
        TranslationHandler handler = new("""
            {"status":"pulling manifest"}
            {"status":"pulling layer","total":10,"completed":5}
            {"status":"pulling layer","total":10,"completed":10}
            {"status":"verifying"}
            {"status":"success"}
            """);
        using HttpClient http = new(handler);
        List<int> values = new();
        await new CaptionTranslator(http).PullAsync(new InlineProgress(values.Add), default);
        Assert.Equal([0, 50, 99, 100], values);
        Assert.Equal("http://127.0.0.1:11434/api/pull", handler.Endpoint!.AbsoluteUri);
        Assert.Equal("qwen3:1.7b", handler.Body.GetProperty("model").GetString());
        Assert.True(handler.Body.GetProperty("stream").GetBoolean());
        Assert.Null(handler.Authorization);
    }

    [Fact]
    public async Task CancelledPullStopsWithoutReportingSuccess()
    {
        using CancellationTokenSource stop = new();
        using HttpClient http = new(new TranslationHandler("""
            {"status":"pulling","total":10,"completed":5}
            {"status":"success"}
            """));
        Action cancel = stop.Cancel;
        InlineProgress progress = new(value =>
        {
            Assert.NotEqual(100, value);
            if (value == 50)
            {
                cancel();
            }
        });
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            new CaptionTranslator(http).PullAsync(progress, stop.Token));
    }

    [Theory]
    [InlineData("""{"error":"private"}""")]
    [InlineData("""{"status":"pulling"}""")]
    public async Task PullHandlesErrorFramesAndTruncatedReplies(string response)
    {
        using HttpClient http = new(new TranslationHandler(response));
        InlineProgress progress = new(value => Assert.NotEqual(100, value));
        InvalidOperationException error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new CaptionTranslator(http).PullAsync(progress, default));
        Assert.DoesNotContain("private", error.Message);
    }
}
