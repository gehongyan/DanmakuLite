using System.Net;
using System.Net.Http;

namespace DanmakuLite.Tests.Updates;

internal sealed class UpdateHandler(Func<int, HttpResponseMessage> respond) : HttpMessageHandler
{
    internal UpdateHandler(params HttpContent[] replies)
        : this(index => new HttpResponseMessage(HttpStatusCode.OK) { Content = replies[index] })
    {
    }

    internal List<Uri> Requests { get; } = [];

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.NotNull(request.RequestUri);
        Requests.Add(request.RequestUri);
        return Task.FromResult(respond(Requests.Count - 1));
    }
}
