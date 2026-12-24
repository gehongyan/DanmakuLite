using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;

namespace DanmakuLite.Updates;

internal sealed class UpdateFeed(HttpClient client, Uri root, string publicKey)
{
    private const int MaxManifestBytes = 16 * 1024;
    private readonly Uri _root = root.IsAbsoluteUri && root.Scheme == Uri.UriSchemeHttps &&
        root.AbsolutePath.EndsWith('/') && root.UserInfo.Length == 0 && root.Query.Length == 0 && root.Fragment.Length == 0
            ? root : throw new ArgumentException("更新源必须是以 / 结尾的 HTTPS 目录。", nameof(root));

    public async Task<UpdateRelease?> CheckAsync(Version current, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));
        try
        {
            var token = timeout.Token;
            using var response = await client.GetAsync(new Uri(_root, "latest.json"),
                HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
            if (response.StatusCode != HttpStatusCode.OK)
                throw new InvalidOperationException("暂时无法获取更新清单，请稍后再试。");
            if (response.Content.Headers.ContentLength > MaxManifestBytes)
                throw new InvalidOperationException("更新清单过大。");

            await using var stream = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
            var buffer = new byte[MaxManifestBytes + 1];
            int length = await stream.ReadAtLeastAsync(buffer, buffer.Length, false, token).ConfigureAwait(false);
            if (length > MaxManifestBytes) throw new InvalidOperationException("更新清单过大。");
            var release = UpdateRelease.Verify(buffer.AsMemory(0, length), publicKey);
            return release.Version > current ? release : null;
        }
        catch (Exception ex) when (!ct.IsCancellationRequested &&
            ex is HttpRequestException or IOException or OperationCanceledException)
        {
            throw new InvalidOperationException("检查更新失败，请检查网络后重试。", ex);
        }
    }

    public async Task<string> DownloadAsync(UpdateRelease release, string directory, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromMinutes(2));
        try
        {
            var token = timeout.Token;
            // 来源固定在应用内。清单不能改变安装包的下载地址或本地文件名。
            using var response = await client.GetAsync(new Uri(_root, release.FileName),
                HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
            if (response.StatusCode != HttpStatusCode.OK)
                throw new InvalidOperationException("暂时无法下载安装包，请稍后再试。");
            if (response.Content.Headers.ContentLength is long size && size != release.Size)
                throw CorruptPackage();

            await using var input = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
            var target = Path.Combine(Directory.CreateDirectory(directory).FullName, release.FileName);
            var staging = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                await SaveVerifiedAsync(input, staging, release, token).ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                File.Move(staging, target, true);
                return target;
            }
            finally { File.Delete(staging); }
        }
        catch (Exception ex) when (!ct.IsCancellationRequested &&
            ex is HttpRequestException or IOException or UnauthorizedAccessException or OperationCanceledException)
        {
            throw new InvalidOperationException("下载安装包失败，请检查网络和目录写入权限后重试。", ex);
        }
    }

    private static async Task SaveVerifiedAsync(Stream input, string path, UpdateRelease release, CancellationToken ct)
    {
        await using var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None,
            bufferSize: 65536, useAsync: true);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[64 * 1024];
        int read;
        while ((read = await input.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
        {
            if (output.Position + read > release.Size) throw CorruptPackage();
            hash.AppendData(buffer, 0, read);
            await output.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(false);
        }
        if (output.Position != release.Size || Convert.ToHexStringLower(hash.GetHashAndReset()) != release.Sha256)
            throw CorruptPackage();
    }

    private static InvalidOperationException CorruptPackage() => new("安装包校验失败，请重新下载。");
}
