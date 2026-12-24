using System.Net;
using System.Text;
using DanmakuLite.Bilibili.Api;

namespace DanmakuLite.Bilibili.Tests.Api;

internal sealed class ApiHandler : HttpMessageHandler
{
    private readonly Queue<Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>>> _replies = new();

    internal int RequestCount { get; private set; }

    internal BilibiliClient SignedIn()
    {
        var client = new BilibiliClient(this);
        client.ImportSession("""
            [
              {"Name":"SESSDATA","Value":"test-session"},
              {"Name":"bili_jct","Value":"test-csrf"},
              {"Name":"DedeUserID","Value":"789"},
              {"Name":"buvid3","Value":"test-device"}
            ]
            """);
        return client;
    }

    internal void Queue(string json, params string[] cookies) =>
        Queue((_, _) => Task.FromResult(Reply(json, cookies)));

    internal void Queue(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> reply) =>
        _replies.Enqueue(reply);

    internal static HttpResponseMessage Reply(string json, params string[] cookies)
    {
        var response = new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        };
        foreach (var cookie in cookies)
            response.Headers.TryAddWithoutValidation("Set-Cookie", cookie + "; Domain=.bilibili.com; Path=/; Secure; HttpOnly");
        return response;
    }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        RequestCount++;
        return _replies.Dequeue()(request, ct);
    }
}
