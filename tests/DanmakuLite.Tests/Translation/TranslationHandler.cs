using System.Net;
using System.Net.Http;
using System.Text.Json;

namespace DanmakuLite.Tests.Translation;

internal sealed class TranslationHandler(string reply, HttpStatusCode status = HttpStatusCode.OK) : HttpMessageHandler
{
    public Uri? Endpoint { get; private set; }
    public string? Authorization { get; private set; }
    public string? GoogleKey { get; private set; }
    public string? Form { get; private set; }
    public JsonElement Body { get; private set; }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.False(request.Headers.Contains("Cookie"));
        Endpoint = request.RequestUri;
        Authorization = request.Headers.Authorization?.ToString();
        GoogleKey = request.Headers.TryGetValues("X-Goog-Api-Key", out IEnumerable<string>? values)
            ? values.Single()
            : null;
        Assert.NotNull(request.Content);
        string content = await request.Content.ReadAsStringAsync(ct);
        if (request.Content.Headers.ContentType?.MediaType == "application/x-www-form-urlencoded")
        {
            Form = content;
        }
        else
        {
            using JsonDocument document = JsonDocument.Parse(content);
            Body = document.RootElement.Clone();
        }
        return new HttpResponseMessage(status) { Content = new StringContent(reply) };
    }
}
