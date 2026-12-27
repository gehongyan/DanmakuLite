using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Security;
using System.Security.Cryptography;
using DanmakuLite.Services.Downloads;

namespace DanmakuLite.Services.Ffmpeg;

internal static class PortableFfmpeg
{
    internal const string Version = "9.1";
    private const string Build = "ffmpeg-" + Version + "-essentials_build";
    private const string Source = "https://github.com/GyanD/codexffmpeg/releases/download/"
        + Version
        + "/"
        + Build
        + ".zip";
    // Gyan 发行文件和 WinGet 的 Gyan.FFmpeg.Essentials 清单共同确认，升级版本时一起更新。
    private const int PackageSize = 119_467_219;
    private const string PackageHash = "B9BBBB3ACECE000CBEEC994F856649354E52C773807841E78908374B24D658FD";
    private const int MaxExecutableSize = 512 * 1024 * 1024;
    private static readonly SemaphoreSlim InstallLock = new(1);
    private static readonly HttpClient Http = new(new SocketsHttpHandler
    {
        AllowAutoRedirect = false,
        UseCookies = false,
        ConnectTimeout = TimeSpan.FromSeconds(15),
        PooledConnectionLifetime = TimeSpan.FromMinutes(5)
    })
    { Timeout = Timeout.InfiniteTimeSpan };

    internal static string? InstallDirectory =>
        GetInstallDirectory(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));

    internal static string? GetInstallDirectory(string root)
    {
        if (!Path.IsPathFullyQualified(root) || !char.IsAsciiLetter(root[0]) || root[1] != ':')
        {
            return null;
        }

        if (new DriveInfo(root).DriveType != DriveType.Fixed)
        {
            return null;
        }

        return Path.Combine(root, "DanmakuLite", "Tools", "FFmpeg", Version);
    }

    internal static Task InstallAsync(CancellationToken ct)
    {
        string folder = InstallDirectory ?? throw new InvalidOperationException("没有可用的本机安装目录，请手动选择 ffmpeg.exe。");
        return InstallAsync(Http, folder, PackageSize, PackageHash, ct);
    }

    internal static async Task InstallAsync(
        HttpClient client,
        string directory,
        long size,
        string sha256,
        CancellationToken ct)
    {
        await InstallLock.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromMinutes(10));
            CancellationToken token = timeout.Token;
            string target = Path.Combine(directory, "ffmpeg.exe");
            if (Path.Exists(target))
            {
                throw AlreadyExists();
            }

            Directory.CreateDirectory(directory);
            string staging = Path.Combine(directory, Guid.NewGuid().ToString("N"));
            // 从下载到解压始终持有同一个独占句柄，防止校验后文件被换掉。
            await using FileStream zip = new(staging + ".zip.tmp", FileMode.CreateNew, FileAccess.ReadWrite,
                FileShare.None, 65536, FileOptions.Asynchronous | FileOptions.DeleteOnClose);
            await DownloadAsync(client, zip, size, token).ConfigureAwait(false);
            zip.Position = 0;
            byte[] hash = await SHA256.HashDataAsync(zip, token).ConfigureAwait(false);
            if (Convert.ToHexString(hash) != sha256)
            {
                throw CorruptPackage();
            }

            zip.Position = 0;
            using ZipArchive archive = new(zip, ZipArchiveMode.Read, leaveOpen: true);
            ZipArchiveEntry[] matches = archive.Entries.Where(entry =>
                entry.FullName.Replace('\\', '/') == Build + "/bin/ffmpeg.exe").Take(2).ToArray();
            if (matches.Length != 1 || matches[0].Length is <= 0 or > MaxExecutableSize)
            {
                throw CorruptPackage();
            }

            await ExtractAsync(matches[0], staging + ".exe.tmp", target, token).ConfigureAwait(false);
        }
        catch (OperationCanceledException ex) when (!ct.IsCancellationRequested)
        {
            throw new InvalidOperationException("下载 FFmpeg 超时，请检查网络后重试。", ex);
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or InvalidDataException
                                   or UnauthorizedAccessException or SecurityException or NotSupportedException)
        {
            ct.ThrowIfCancellationRequested();
            throw new InvalidOperationException("安装 FFmpeg 失败，请检查网络、磁盘空间和目录写入权限。", ex);
        }
        finally
        {
            InstallLock.Release();
        }
    }

    private static async Task DownloadAsync(HttpClient client, Stream zip, long size, CancellationToken ct)
    {
        using HttpResponseMessage response = await client.GetAsync(Source, HttpCompletionOption.ResponseHeadersRead, ct)
            .ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.Found)
        {
            // GitHub 的发布附件使用临时签名链接。仅允许跳转一次，且必须仍是官方的 HTTPS 资源域。
            Uri? uri = response.Headers.Location;
            if (uri is not { IsAbsoluteUri: true, Scheme: "https", IsDefaultPort: true, UserInfo: "" }
                || uri.Host is not ("release-assets.githubusercontent.com" or "objects.githubusercontent.com"))
            {
                throw new InvalidOperationException("FFmpeg 下载地址异常，已停止安装。");
            }

            using HttpResponseMessage asset = await client.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, ct)
                .ConfigureAwait(false);
            await SaveAsync(asset, zip, size, ct).ConfigureAwait(false);
        }
        else
        {
            await SaveAsync(response, zip, size, ct).ConfigureAwait(false);
        }
    }

    private static async Task SaveAsync(HttpResponseMessage response, Stream zip, long size, CancellationToken ct)
    {
        if (response.StatusCode != HttpStatusCode.OK)
        {
            throw new InvalidOperationException("暂时无法下载 FFmpeg，请稍后再试。");
        }

        if (response.Content.Headers.ContentLength is { } length && length != size)
        {
            throw CorruptPackage();
        }

        await using Stream input = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        await PackageTransfer.CopyExactlyAsync(input, zip, size, CorruptPackage, ct).ConfigureAwait(false);
    }

    private static async Task ExtractAsync(ZipArchiveEntry entry, string staging, string target, CancellationToken ct)
    {
        await using Stream input = entry.Open();
        FileStream output = new(staging, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, useAsync: true);
        try
        {
            await using (output)
            {
                await PackageTransfer.CopyExactlyAsync(input, output, entry.Length, CorruptPackage, ct)
                    .ConfigureAwait(false);
            }

            ct.ThrowIfCancellationRequested();
            // 临时文件与目标同目录，最后一步原子发布。其他进程抢先完成时保留其文件。
            File.Move(staging, target, overwrite: false);
        }
        catch (IOException) when (Path.Exists(target))
        {
            throw AlreadyExists();
        }
        finally
        {
            File.Delete(staging);
        }
    }

    private static InvalidOperationException CorruptPackage() => new("FFmpeg 安装包校验失败，请重新下载。");
    private static InvalidOperationException AlreadyExists() => new("目标位置已有 ffmpeg.exe，未覆盖。请重新检测或选择文件。");
}
