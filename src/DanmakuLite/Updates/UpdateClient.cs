using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;

namespace DanmakuLite.Updates;

internal sealed class UpdateClient : IDisposable
{
    private const string Oss = "https://gexiaohe.oss-cn-beijing.aliyuncs.com/danmaku-lite/updates/windows/x64/release/";
    private const string GitHub = "https://github.com/gehongyan/DanmakuLite/releases/";
    private readonly HttpClient _oss = CreateClient(false);
    private readonly HttpClient _github = CreateClient(true);
    private readonly string _key;

    public UpdateClient()
    {
        using var stream = typeof(UpdateClient).Assembly.GetManifestResourceStream("DanmakuLite.UpdateKey")!;
        using var reader = new StreamReader(stream);
        _key = reader.ReadToEnd().Trim();
    }

    private static HttpClient CreateClient(bool redirect) => new(new SocketsHttpHandler
    {
        AllowAutoRedirect = redirect, MaxAutomaticRedirections = 5, UseCookies = false,
        ConnectTimeout = TimeSpan.FromSeconds(6), PooledConnectionLifetime = TimeSpan.FromMinutes(5)
    });

    public async Task<UpdateRelease?> CheckAsync(bool manual, CancellationToken ct)
    {
        var mirror = new UpdateFeed(_github, new Uri(GitHub + "latest/download/"), _key);
        UpdateRelease? release;
        try
        {
            release = await new UpdateFeed(_oss, new Uri(Oss), _key).CheckAsync(AppVersion.Current, ct);
        }
        catch (InvalidOperationException) when (!ct.IsCancellationRequested)
        {
            return await mirror.CheckAsync(AppVersion.Current, ct);
        }
        if (!manual) return release;
        // 手动检查时也覆盖 GitHub 已发布但 OSS 仍在同步的时间段。
        try { return await mirror.CheckAsync(release?.Version ?? AppVersion.Current, ct) ?? release; }
        catch (InvalidOperationException) when (!ct.IsCancellationRequested) { return release; }
    }

    public async Task<string> DownloadAsync(UpdateRelease update, CancellationToken ct)
    {
        var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "DanmakuLite", "Updates");
        try
        {
            return await new UpdateFeed(_oss, new Uri(Oss), _key).DownloadAsync(update, folder, ct);
        }
        catch (InvalidOperationException) when (!ct.IsCancellationRequested)
        {
            var root = new Uri($"{GitHub}download/v{update.Version}/");
            return await new UpdateFeed(_github, root, _key).DownloadAsync(update, folder, ct);
        }
    }

    public static void Launch(string path, UpdateRelease update)
    {
        // 保持只读句柄直到创建安装进程，阻止校验后被改写或替换。
        using var file = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (update.Version <= AppVersion.Current || file.Length != update.Size ||
            Convert.ToHexStringLower(SHA256.HashData(file)) != update.Sha256)
            throw new InvalidOperationException("安装包已变化，请重新下载。");
        using var process = Process.Start(new ProcessStartInfo(path)
        {
            UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(path),
            ArgumentList = { "/UPDATE" }
        }) ?? throw new InvalidOperationException("无法启动安装程序。");
    }

    public void Dispose()
    {
        _oss.Dispose();
        _github.Dispose();
    }
}
