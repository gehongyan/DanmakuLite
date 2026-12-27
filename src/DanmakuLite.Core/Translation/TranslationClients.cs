using System.Net.Http;

namespace DanmakuLite.Translation;

// 仅在 UI 线程选择服务，实际请求可并发。地址、模型和密钥由每条翻译任务单独捕获。
internal sealed class TranslationClients : IDisposable
{
    private HttpClient? _local;
    private HttpClient? _remote;
    private CaptionTranslator? _direct;
    private CaptionTranslator? _online;
    private bool _disposed;

    internal Func<string, CancellationToken, Task<string>>? Bind(TranslationOptions options, string? key)
    {
        if (options.Mode == TranslationMode.Off)
        {
            return null;
        }

        CaptionTranslator translator = Get(options);
        return (line, token) => translator.TranslateAsync(options, key, line, token);
    }

    internal CaptionTranslator Get(TranslationOptions options)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        bool local = options.Mode == TranslationMode.Ollama
            || options.Mode == TranslationMode.OpenAi
            && Uri.TryCreate(options.Endpoint, UriKind.Absolute, out Uri? endpoint) && endpoint.IsLoopback;
        if (local)
        {
            return _direct ??= new CaptionTranslator(_local = CreateClient(useProxy: false));
        }

        return _online ??= new CaptionTranslator(_remote = CreateClient(useProxy: true));
    }

    private static HttpClient CreateClient(bool useProxy) => new(new SocketsHttpHandler
    {
        UseProxy = useProxy,
        AllowAutoRedirect = false,
        UseCookies = false,
        PooledConnectionLifetime = TimeSpan.FromMinutes(10)
    })
    {
        Timeout = Timeout.InfiniteTimeSpan
    };

    public void Dispose()
    {
        _disposed = true;
        _local?.Dispose();
        _remote?.Dispose();
    }
}
