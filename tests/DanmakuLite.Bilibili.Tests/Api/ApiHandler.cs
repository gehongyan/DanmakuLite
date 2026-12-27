using System.Net;
using System.Text;
using DanmakuLite.Bilibili.Api;

namespace DanmakuLite.Bilibili.Tests.Api;

internal sealed class ApiHandler : HttpMessageHandler
{
    private readonly Queue<Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>>> _replies = new();

    private readonly List<(HttpMethod Method, Uri Uri, Uri? Referrer)> _requests = [];

    internal IReadOnlyList<(HttpMethod Method, Uri Uri, Uri? Referrer)> Requests => _requests;
    internal int RequestCount => _requests.Count;

    internal RequestGate PauseNext(string json)
    {
        RequestGate gate = new();
        Queue(async (_, token) =>
        {
            await gate.PauseAsync(token);
            return Reply(json);
        });
        return gate;
    }

    internal BilibiliClient SignedIn(TimeProvider? clock = null)
    {
        BilibiliClient client = new(this, clock);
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
        HttpResponseMessage response = new(HttpStatusCode.OK)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        };
        foreach (string cookie in cookies)
        {
            response.Headers.TryAddWithoutValidation(
                "Set-Cookie",
                cookie + "; Domain=.bilibili.com; Path=/; Secure; HttpOnly");
        }

        return response;
    }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        Uri uri = request.RequestUri ?? throw new InvalidOperationException("模拟请求缺少地址。");
        _requests.Add((request.Method, uri, request.Headers.Referrer));
        return _replies.Dequeue()(request, ct);
    }
}
