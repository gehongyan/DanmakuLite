using System.IO.Compression;

namespace DanmakuLite.Speech.Installation;

internal static class SpeechInstaller
{
    private static readonly SemaphoreSlim InstallLock = new(1);

    internal static async Task InstallAsync(
        SpeechFiles files,
        string target,
        IProgress<int> progress,
        CancellationToken ct)
    {
        await InstallLock.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (!await files.VerifyAsync(target, ct).ConfigureAwait(false))
            {
                await PrepareAndInstallAsync(files, target, progress, ct).ConfigureAwait(false);
            }

            progress.Report(100);
        }
        finally
        {
            InstallLock.Release();
        }
    }

    private static async Task PrepareAndInstallAsync(
        SpeechFiles files,
        string target,
        IProgress<int> progress,
        CancellationToken ct)
    {
        string staging = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
        Directory.CreateDirectory(staging);
        try
        {
            SpeechDownload download = new(staging, files.DownloadBytes, progress);
            download.Advance(0);
            await download.FetchAsync(SpeechFiles.RuntimeBase, SpeechFiles.RuntimePackage, ct).ConfigureAwait(false);
            await ExtractRuntimeAsync(staging, ct).ConfigureAwait(false);

            foreach (SpeechFile file in files.Models)
            {
                // 修复词表时复用已经校验通过的模型，避免重新下载大型文件。
                if (await file.VerifyAsync(target, ct).ConfigureAwait(false))
                {
                    download.Advance(file.Size);
                }
                else
                {
                    await download.FetchAsync(files.ModelBase, file, ct).ConfigureAwait(false);
                }
            }

            await CommitAsync(files.Installed, staging, target, ct).ConfigureAwait(false);
        }
        finally
        {
            if (Directory.Exists(staging))
            {
                Directory.Delete(staging, true);
            }
        }
    }

    private static async Task ExtractRuntimeAsync(string staging, CancellationToken ct)
    {
        string package = Path.Combine(staging, SpeechFiles.RuntimePackage.Name);
        using (ZipArchive archive = ZipFile.OpenRead(package))
        {
            foreach (SpeechFile library in SpeechFiles.Libraries)
            {
                ZipArchiveEntry? entry = archive.GetEntry("runtimes/win-x64/native/" + library.Name);
                if (entry?.Length != library.Size)
                {
                    throw SpeechFile.CorruptFile();
                }

                await using Stream input = entry.Open();
                await using FileStream output = File.Create(Path.Combine(staging, library.Name));
                await input.CopyToAsync(output, ct).ConfigureAwait(false);
            }
        }

        File.Delete(package);
        foreach (SpeechFile library in SpeechFiles.Libraries)
        {
            await library.VerifyOrThrowAsync(staging, ct).ConfigureAwait(false);
        }
    }

    internal static async Task CommitAsync(SpeechFile[] files, string staging, string target, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (!Directory.Exists(target))
        {
            Directory.Move(staging, target);
            return;
        }

        // 已有目录可能包含用户手动放入的文件，只修复清单中损坏或缺失的部分。
        foreach (SpeechFile file in files)
        {
            if (!await file.VerifyAsync(target, ct).ConfigureAwait(false))
            {
                File.Move(Path.Combine(staging, file.Name), Path.Combine(target, file.Name), true);
            }
        }
    }
}
