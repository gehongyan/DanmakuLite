using System.Net;
using System.Net.Http;
using DanmakuLite.Translation;

namespace DanmakuLite.Tests.Translation;

public sealed class ModelListTests
{
    private static readonly TranslationOptions Cloud = new(TranslationMode.OpenAI, Endpoint: "https://example.invalid/sub/v1/");

    private static HttpResponseMessage Reply(string body, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new StringContent(body) };

    private static HttpClient ModelClient(Func<HttpRequestMessage, HttpResponseMessage> reply) =>
        new(new TranslationRequestHandler((request, _) =>
        {
            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.Null(request.Content);
            Assert.False(request.Headers.Contains("Cookie"));
            Assert.False(request.Headers.Contains("X-Goog-Api-Key"));
            return Task.FromResult(reply(request));
        }));

    [Fact]
    public async Task OllamaListsLocalTagsWithoutCloudCredentials()
    {
        List<(Uri? Uri, bool Authorized)> requests = [];
        using var http = ModelClient(request =>
        {
            requests.Add((request.RequestUri, request.Headers.Authorization != null));
            return Reply("""{"models":[{"name":"z:1","model":"z:1"},{"model":"a:2"},{"name":"z:1"}]}""");
        });
        var local = Cloud with { Mode = TranslationMode.Ollama };
        var result = await new CaptionTranslator(http).ListModelsAsync(local, "cloud-key", default);
        var (uri, authorized) = Assert.Single(requests);
        Assert.Equal("http://127.0.0.1:11434/api/tags", uri?.AbsoluteUri);
        Assert.False(authorized);
        Assert.Equal(["a:2", "z:1"], result);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("test-key")]
    public async Task OpenAiCollectsAllPagesWithoutFollowingExternalLinks(string? key)
    {
        List<string> addresses = [];
        using var http = ModelClient(request =>
        {
            addresses.Add(request.RequestUri!.AbsoluteUri);
            Assert.Equal(key == null ? null : "Bearer test-key", request.Headers.Authorization?.ToString());
            return addresses.Count == 1 ? Reply("""
                {"data":[{"id":"zed"},{"id":"vendor/a:b"}],"has_more":true,"last_id":"vendor/a:b","next":"https://other.invalid"}
                """) : Reply("""
                {"data":[{"id":"zed"},{"id":"audio"},{"id":"Audio"},{"id":"another"},{"id":"  "},{"id":"bad\nname"},{}]}
                """);
        });
        var result = await new CaptionTranslator(http).ListModelsAsync(Cloud, key, default);
        Assert.Equal(["Audio", "another", "audio", "vendor/a:b", "zed"], result);
        Assert.Equal(["https://example.invalid/sub/v1/models", "https://example.invalid/sub/v1/models?after=vendor%2Fa%3Ab"], addresses);
        Assert.Null(http.DefaultRequestHeaders.Authorization);
    }

    [Fact]
    public async Task EmptyAndLargeCatalogsAreSupported()
    {
        using var http = ModelClient(request => request.RequestUri!.IsLoopback ? Reply("""{"models":[]}""") :
            Reply("""{"data":["another",{"id":"custom"}]}""" + new string(' ', 70_000)));
        var client = new CaptionTranslator(http);
        Assert.Empty(await client.ListModelsAsync(Cloud with { Mode = TranslationMode.Ollama }, null, default));
        Assert.Equal(["another", "custom"], await client.ListModelsAsync(Cloud, null, default));
    }

    [Fact]
    public async Task InvalidOptionsAndCancellationNeverContactAProvider()
    {
        using var http = ModelClient(_ => throw new NotSupportedException());
        var client = new CaptionTranslator(http);
        foreach (var options in new[]
        {
            Cloud with { Mode = TranslationMode.Off }, Cloud with { Mode = TranslationMode.Google },
            Cloud with { Mode = TranslationMode.Baidu }, Cloud with { Endpoint = "http://example.invalid" },
            Cloud with { Endpoint = "https://example.invalid/v1?key=secret" }
        })
            await Assert.ThrowsAsync<InvalidOperationException>(() => client.ListModelsAsync(options, "test-key", default));
        await Assert.ThrowsAsync<InvalidOperationException>(() => client.ListModelsAsync(Cloud, "bad\nkey", default));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.ListModelsAsync(Cloud, null, new CancellationToken(true)));
    }

    [Fact]
    public async Task CancellingAnActiveRequestPreservesCallerCancellation()
    {
        using var stop = new CancellationTokenSource();
        TaskCompletionSource started = new(TaskCreationOptions.RunContinuationsAsynchronously);
        using var http = new HttpClient(new TranslationRequestHandler((_, ct) =>
        {
            started.SetResult();
            return new TaskCompletionSource<HttpResponseMessage>(TaskCreationOptions.RunContinuationsAsynchronously)
                .Task.WaitAsync(TimeSpan.FromSeconds(5), ct);
        }));
        Task request = new CaptionTranslator(http).ListModelsAsync(Cloud, null, stop.Token);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await stop.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => request);
    }

    [Theory]
    [InlineData(HttpStatusCode.TemporaryRedirect, "private")]
    [InlineData(HttpStatusCode.Unauthorized, "private")]
    [InlineData(HttpStatusCode.NotFound, "private")]
    [InlineData(HttpStatusCode.OK, """{"error":{"message":"private"},"data":[]}""")]
    [InlineData(HttpStatusCode.OK, """{"data":"private"}""")]
    [InlineData(HttpStatusCode.OK, """{"data":[],"has_more":true}""")]
    [InlineData(HttpStatusCode.OK, "private")]
    public async Task InvalidListsExposeNeitherProviderMessagesNorCredentials(HttpStatusCode status, string body)
    {
        using var http = ModelClient(_ => Reply(body, status));
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new CaptionTranslator(http).ListModelsAsync(Cloud, "test-key", default));
        Assert.DoesNotContain("private", error.Message);
        Assert.DoesNotContain("test-key", error.Message);
    }

    [Fact]
    public async Task OversizedCatalogsAndRepeatingCursorsAreRejected()
    {
        var oversized = Reply("""{"data":[]}""");
        oversized.Content.Headers.ContentLength = 8 * 1024 * 1024 + 1;
        const string page = """{"data":[{"id":"a"}],"has_more":true,"last_id":"a"}""";
        int count = 0;
        using var http = ModelClient(_ => ++count == 1 ? oversized : Reply(page));
        var client = new CaptionTranslator(http);
        await Assert.ThrowsAsync<InvalidOperationException>(() => client.ListModelsAsync(Cloud, null, default));
        await Assert.ThrowsAsync<InvalidOperationException>(() => client.ListModelsAsync(Cloud, null, default));
        Assert.Equal(3, count);
    }
}
