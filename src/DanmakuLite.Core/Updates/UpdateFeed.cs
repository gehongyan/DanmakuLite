using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using DanmakuLite.Services.Downloads;

namespace DanmakuLite.Updates;

internal sealed class UpdateFeed(HttpClient client, Uri root, string publicKey)
{
    private const int MaxManifestBytes = UpdateRelease.MaxManifestBytes;
    private readonly Uri _root = root.IsAbsoluteUri && root.Scheme == Uri.UriSchemeHttps
        && root.AbsolutePath.EndsWith('/')
        && root.UserInfo.Length == 0
        && root.Query.Length == 0
        && root.Fragment.Length == 0
            ? root : throw new ArgumentException("更新源必须是以 / 结尾的 HTTPS 目录。", nameof(root));

    public async Task<UpdateRelease?> CheckAsync(
        Version current,
        CancellationToken ct,
        UpdateChannel? channel = null,
        bool switching = false)
    {
        ct.ThrowIfCancellationRequested();
        using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));
        try
        {
            CancellationToken token = timeout.Token;
            using HttpResponseMessage response = await GetAsync("latest.json", token).ConfigureAwait(false);
            if (response.StatusCode != HttpStatusCode.OK)
            {
                throw new UpdateSourceException($"获取更新清单失败（HTTP {(int)response.StatusCode}）。");
            }

            if (response.Content.Headers.ContentLength > MaxManifestBytes)
            {
                throw new UpdateSourceException("更新清单过大。");
            }

            await using Stream stream = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
            byte[] buffer = new byte[MaxManifestBytes + 1];
            int length = await stream.ReadAtLeastAsync(buffer, buffer.Length, false, token).ConfigureAwait(false);
            if (length > MaxManifestBytes)
            {
                throw new UpdateSourceException("更新清单过大。");
            }

            UpdateRelease release = UpdateRelease.Verify(buffer.AsMemory(0, length), publicKey, channel);
            return release.Version > current || switching && release.Version == current ? release : null;
        }
        catch (InvalidOperationException ex) when (ex is not UpdateSourceException)
        {
            throw new UpdateSourceException(ex.Message, ex);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested
            && ex is HttpRequestException or IOException or OperationCanceledException)
        {
            string message = ex is OperationCanceledException ? "检查更新超时。" : "检查更新失败，请检查网络后重试。";
            throw new UpdateSourceException(message, ex);
        }
    }

    public Task<string> DownloadAsync(UpdateRelease release, string directory, CancellationToken ct) =>
        DownloadAsync(release.Installer, directory, ct);

    internal async Task<string> DownloadAsync(UpdateArtifact release, string directory, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromMinutes(release.Size > 8 * 1024 * 1024 ? 15 : 3));
        try
        {
            CancellationToken token = timeout.Token;
            // 用户可能在上次下载完成后取消了安装。只复用与本次签名清单完全一致的文件。
            await Task.CompletedTask.ConfigureAwait(ConfigureAwaitOptions.ForceYielding);
            token.ThrowIfCancellationRequested();
            string folder = Path.GetFullPath(directory);
            string target = Path.Combine(folder, release.FileName);
            UpdatePackageCache.CheckPath(target);
            if (await UpdatePackageCache.MatchesAsync(target, release, token).ConfigureAwait(false))
            {
                token.ThrowIfCancellationRequested();
                return target;
            }

            // 来源固定在应用内。清单不能改变安装包的下载地址或本地文件名。
            using HttpResponseMessage response = await GetAsync(release.FileName, token).ConfigureAwait(false);
            if (response.StatusCode != HttpStatusCode.OK)
            {
                throw new UpdateSourceException($"下载安装包失败（HTTP {(int)response.StatusCode}）。");
            }

            if (response.Content.Headers.ContentLength is { } size && size != release.Size)
            {
                throw CorruptPackage();
            }

            await using Stream input = await OpenResponseAsync(response.Content, token).ConfigureAwait(false);
            UpdatePackageCache.CheckPath(target);
            Directory.CreateDirectory(folder);
            string staging = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                await SaveVerifiedAsync(input, staging, release, token).ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                UpdatePackageCache.CheckPath(target);
                File.Move(staging, target, true);
                return target;
            }
            finally
            {
                File.Delete(staging);
            }
        }
        catch (Exception ex) when (!ct.IsCancellationRequested
            && ex is HttpRequestException or OperationCanceledException)
        {
            throw DownloadFailed(ex);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new InvalidOperationException("无法保存安装包，请检查可用空间和目录权限。", ex);
        }
    }

    private async Task<HttpResponseMessage> GetAsync(string fileName, CancellationToken token)
    {
        Uri uri = new(_root, fileName);
        try
        {
            for (int redirects = 0; ; redirects++)
            {
                HttpResponseMessage response = await client.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead,
                    token).ConfigureAwait(false);
                if (response.StatusCode is not (HttpStatusCode.MovedPermanently or HttpStatusCode.Found
                    or HttpStatusCode.SeeOther or HttpStatusCode.TemporaryRedirect or HttpStatusCode.PermanentRedirect))
                {
                    return response;
                }

                // 国内镜像必须直连。GitHub 的 latest 和发布附件只允许在官方域名间跳转。
                using (response)
                {
                    if (_root.Host != "github.com" || redirects >= 5 || response.Headers.Location is not { } location
                        || !Uri.TryCreate(uri, location, out Uri? next) || next.Scheme != Uri.UriSchemeHttps
                        || !next.IsDefaultPort || next.UserInfo.Length != 0
                        || next.Host is not ("github.com" or "release-assets.githubusercontent.com"
                            or "objects.githubusercontent.com"))
                    {
                        throw new UpdateSourceException("更新源返回了不允许的重定向。");
                    }
                    uri = next;
                }
            }
        }
        catch (IOException ex)
        {
            throw new UpdateSourceException("读取更新源失败，请检查网络后重试。", ex);
        }
    }

    private static async Task<Stream> OpenResponseAsync(HttpContent content, CancellationToken token)
    {
        try
        {
            return await content.ReadAsStreamAsync(token).ConfigureAwait(false);
        }
        catch (IOException ex)
        {
            throw DownloadFailed(ex);
        }
    }

    private static async Task SaveVerifiedAsync(Stream input, string path, UpdateArtifact release, CancellationToken ct)
    {
        await using FileStream output = new(path, FileMode.CreateNew, FileAccess.Write, FileShare.None,
            bufferSize: 65536, useAsync: true);
        using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        await PackageTransfer.CopyExactlyAsync(input, output, release.Size, CorruptPackage, ct, hash, DownloadFailed)
            .ConfigureAwait(false);
        if (Convert.ToHexStringLower(hash.GetHashAndReset()) != release.Sha256)
        {
            throw CorruptPackage();
        }
    }

    private static UpdateSourceException DownloadFailed(Exception error) =>
        new(error is OperationCanceledException ? "下载安装包超时。" : "下载安装包失败，请检查网络后重试。", error);

    private static UpdateSourceException CorruptPackage() => new("安装包校验失败，请重新下载。");
}
