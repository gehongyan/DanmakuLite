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
            using HttpResponseMessage response = await client.GetAsync(new Uri(_root, "latest.json"),
                HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
            if (response.StatusCode != HttpStatusCode.OK)
            {
                throw new InvalidOperationException("暂时无法获取更新清单，请稍后再试。");
            }

            if (response.Content.Headers.ContentLength > MaxManifestBytes)
            {
                throw new InvalidOperationException("更新清单过大。");
            }

            await using Stream stream = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
            byte[] buffer = new byte[MaxManifestBytes + 1];
            int length = await stream.ReadAtLeastAsync(buffer, buffer.Length, false, token).ConfigureAwait(false);
            if (length > MaxManifestBytes)
            {
                throw new InvalidOperationException("更新清单过大。");
            }

            UpdateRelease release = UpdateRelease.Verify(buffer.AsMemory(0, length), publicKey, channel);
            return release.Version > current || switching && release.Version == current ? release : null;
        }
        catch (Exception ex) when (!ct.IsCancellationRequested
            && ex is HttpRequestException or IOException or OperationCanceledException)
        {
            throw new InvalidOperationException("检查更新失败，请检查网络后重试。", ex);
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
            using HttpResponseMessage response = await client.GetAsync(new Uri(_root, release.FileName),
                HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
            if (response.StatusCode != HttpStatusCode.OK)
            {
                throw new InvalidOperationException("暂时无法下载安装包，请稍后再试。");
            }

            if (response.Content.Headers.ContentLength is { } size && size != release.Size)
            {
                throw CorruptPackage();
            }

            await using Stream input = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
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
            && ex is HttpRequestException or IOException or UnauthorizedAccessException or OperationCanceledException)
        {
            throw new InvalidOperationException("下载安装包失败，请检查网络和目录写入权限后重试。", ex);
        }
    }

    private static async Task SaveVerifiedAsync(Stream input, string path, UpdateArtifact release, CancellationToken ct)
    {
        await using FileStream output = new(path, FileMode.CreateNew, FileAccess.Write, FileShare.None,
            bufferSize: 65536, useAsync: true);
        using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        await PackageTransfer.CopyExactlyAsync(input, output, release.Size, CorruptPackage, ct, hash)
            .ConfigureAwait(false);
        if (Convert.ToHexStringLower(hash.GetHashAndReset()) != release.Sha256)
        {
            throw CorruptPackage();
        }
    }

    private static InvalidOperationException CorruptPackage() => new("安装包校验失败，请重新下载。");
}
