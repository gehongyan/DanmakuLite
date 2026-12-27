using System.Net;
using System.Net.Http;

namespace DanmakuLite.Tests.Updates;

internal sealed class UpdateHandler(params HttpContent[] replies) : HttpMessageHandler
{
    internal List<Uri> Requests { get; } = [];

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.NotNull(request.RequestUri);
        Requests.Add(request.RequestUri);
        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = replies[Requests.Count - 1] });
    }
}
