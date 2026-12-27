using System.Net;
using System.Net.Http;
using DanmakuLite.Translation;

namespace DanmakuLite.Tests.Translation;

public sealed class ModelListTests
{
    private static readonly TranslationOptions Cloud = new(
        TranslationMode.OpenAi,
        Endpoint: "https://example.invalid/sub/v1/");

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
        using HttpClient http = ModelClient(request =>
        {
            requests.Add((request.RequestUri, request.Headers.Authorization != null));
            return Reply("""{"models":[{"name":"z:1","model":"z:1"},{"model":"a:2"},{"name":"z:1"}]}""");
        });
        TranslationOptions local = Cloud with { Mode = TranslationMode.Ollama };
        IReadOnlyList<string> result = await new CaptionTranslator(http).ListModelsAsync(local, "cloud-key", default);
        (Uri? uri, bool authorized) = Assert.Single(requests);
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
        using HttpClient http = ModelClient(request =>
        {
            Assert.NotNull(request.RequestUri);
            addresses.Add(request.RequestUri.AbsoluteUri);
            Assert.Equal(key == null ? null : "Bearer test-key", request.Headers.Authorization?.ToString());
            return addresses.Count == 1 ? Reply("""
                {"data":[{"id":"zed"},{"id":"vendor/a:b"}],"has_more":true,
                    "last_id":"vendor/a:b","next":"https://other.invalid"}
                """) : Reply("""
                {"data":[{"id":"zed"},{"id":"audio"},{"id":"Audio"},{"id":"another"},{"id":"  "},{"id":"bad\nname"},{}]}
                """);
        });
        IReadOnlyList<string> result = await new CaptionTranslator(http).ListModelsAsync(Cloud, key, default);
        Assert.Equal(["Audio", "another", "audio", "vendor/a:b", "zed"], result);
        Assert.Equal(
        [
            "https://example.invalid/sub/v1/models",
            "https://example.invalid/sub/v1/models?after=vendor%2Fa%3Ab"
        ], addresses);
        Assert.Null(http.DefaultRequestHeaders.Authorization);
    }

    [Fact]
    public async Task EmptyAndLargeCatalogsAreSupported()
    {
        using HttpClient http = ModelClient(request =>
        {
            Assert.NotNull(request.RequestUri);
            return request.RequestUri.IsLoopback
                ? Reply("""{"models":[]}""")
                : Reply("""{"data":["another",{"id":"custom"}]}""" + new string(' ', 70_000));
        });
        CaptionTranslator client = new(http);
        Assert.Empty(await client.ListModelsAsync(Cloud with { Mode = TranslationMode.Ollama }, null, default));
        Assert.Equal(["another", "custom"], await client.ListModelsAsync(Cloud, null, default));
    }

    [Fact]
    public async Task InvalidOptionsAndCancellationNeverContactAProvider()
    {
        using HttpClient http = ModelClient(_ => throw new NotSupportedException());
        CaptionTranslator client = new(http);
        foreach (TranslationOptions options in new[]
        {
            Cloud with { Mode = TranslationMode.Off }, Cloud with { Mode = TranslationMode.Google },
            Cloud with { Mode = TranslationMode.Baidu }, Cloud with { Endpoint = "http://example.invalid" },
            Cloud with { Endpoint = "https://example.invalid/v1?key=secret" }
        })
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                client.ListModelsAsync(options, "test-key", default));
        }

        await Assert.ThrowsAsync<InvalidOperationException>(() => client.ListModelsAsync(Cloud, "bad\nkey", default));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            client.ListModelsAsync(Cloud, null, new CancellationToken(true)));
    }

    [Fact]
    public async Task CancellingAnActiveRequestPreservesCallerCancellation()
    {
        using CancellationTokenSource stop = new();
        TaskCompletionSource started = new(TaskCreationOptions.RunContinuationsAsynchronously);
        using HttpClient http = new(new TranslationRequestHandler((_, ct) =>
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
        using HttpClient http = ModelClient(_ => Reply(body, status));
        InvalidOperationException error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new CaptionTranslator(http).ListModelsAsync(Cloud, "test-key", default));
        Assert.DoesNotContain("private", error.Message);
        Assert.DoesNotContain("test-key", error.Message);
    }

    [Fact]
    public async Task OversizedCatalogsAndRepeatingCursorsAreRejected()
    {
        HttpResponseMessage oversized = Reply("""{"data":[]}""");
        oversized.Content.Headers.ContentLength = 8 * 1024 * 1024 + 1;
        const string page = """{"data":[{"id":"a"}],"has_more":true,"last_id":"a"}""";
        int count = 0;
        using HttpClient http = ModelClient(_ => ++count == 1 ? oversized : Reply(page));
        CaptionTranslator client = new(http);
        await Assert.ThrowsAsync<InvalidOperationException>(() => client.ListModelsAsync(Cloud, null, default));
        await Assert.ThrowsAsync<InvalidOperationException>(() => client.ListModelsAsync(Cloud, null, default));
        Assert.Equal(3, count);
    }
}
