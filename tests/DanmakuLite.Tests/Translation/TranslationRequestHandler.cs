using System.Net.Http;

namespace DanmakuLite.Tests.Translation;

internal sealed class TranslationRequestHandler(
    Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
        send(request, ct);
}
