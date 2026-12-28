using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;

namespace DanmakuLite.Tests.Services.Images;

internal sealed class ImageHandler(Func<int, CancellationToken, Task<HttpResponseMessage>> reply) : HttpMessageHandler
{
    private int _count;

    internal int Count => Volatile.Read(ref _count);

    internal static HttpResponseMessage Image(byte[] bytes)
    {
        ByteArrayContent content = new(bytes);
        content.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        return new HttpResponseMessage(HttpStatusCode.OK) { Content = content };
    }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
    {
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal(Uri.UriSchemeHttps, request.RequestUri?.Scheme);
        Assert.False(request.Headers.Contains("Cookie"));
        return reply(Interlocked.Increment(ref _count), token);
    }
}
