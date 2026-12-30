using System.IO;
using System.Security;
using System.Security.Cryptography;
using DanmakuLite.Delta;

namespace DanmakuLite.Updates;

internal static class UpdatePreparation
{
    internal static async Task<PreparedUpdate> PrepareAsync(
        UpdateRelease release,
        UpdateArtifact artifact,
        Func<UpdateArtifact, CancellationToken, Task<string>> download,
        Func<InstalledLayout?> installation,
        Action<string> status,
        CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (artifact != release.Installer && !release.Deltas.Contains(artifact))
        {
            throw new InvalidOperationException("更新文件与已验证的通道不一致。");
        }

        if (artifact.From != null)
        {
            try
            {
                string path = await download(artifact, token);
                status("正在还原并校验新版本…");
                return await Task.Run(() => Restore(path, release, artifact, installation, token), token);
            }
            catch (Exception error) when (!token.IsCancellationRequested && error is InvalidDataException
                or IOException or UnauthorizedAccessException or InvalidOperationException
                or CryptographicException or SecurityException)
            {
                status($"增量更新不可用，正在下载完整包（{release.Installer.DisplaySize}）");
            }
        }

        token.ThrowIfCancellationRequested();
        string installer = await download(release.Installer, token);
        return await Task.Run(() =>
            new PreparedUpdate(installer, OpenVerified(installer, release.Installer, token)), token);
    }

    private static PreparedUpdate Restore(
        string path,
        UpdateRelease release,
        UpdateArtifact artifact,
        Func<InstalledLayout?> installation,
        CancellationToken token)
    {
        using FileStream patch = OpenVerified(path, artifact, token);
        InstalledLayout layout = installation() ?? throw new InvalidOperationException("无法确定当前安装目录。");
        FileStream lease = layout.Lock();
        try
        {
            if (layout != installation())
            {
                throw new InvalidOperationException("安装记录已改变。");
            }
            UpdatePackageCache.CheckPath(layout.Source);
            UpdatePackageCache.CheckPath(layout.Destination);
            PackageFiles.ClearInactive(layout.Destination);
            DeltaPackage.Apply(layout.Source, layout.Destination, patch, release.Channel.Executable, token);
            return new PreparedUpdate(layout.Destination, lease, layout);
        }
        catch
        {
            lease.Dispose();
            throw;
        }
    }

    private static FileStream OpenVerified(string path, UpdateArtifact artifact, CancellationToken token)
    {
        UpdatePackageCache.CheckPath(path);
        FileStream file = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        try
        {
            if (Path.GetFileName(path) != artifact.FileName || file.Length != artifact.Size
                || Convert.ToHexStringLower(PackageFiles.Digest(file, token)) != artifact.Sha256)
            {
                throw new InvalidOperationException("更新文件已变化，请重新下载。");
            }
            file.Position = 0;
            return file;
        }
        catch
        {
            file.Dispose();
            throw;
        }
    }
}
