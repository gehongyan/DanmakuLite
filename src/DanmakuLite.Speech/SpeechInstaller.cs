using System.IO.Compression;

namespace DanmakuLite.Speech;

internal static class SpeechInstaller
{
    // Keep model downloads separate from the live-room client and its account cookies.
    private static readonly HttpClient Http = new(new SocketsHttpHandler
    {
        UseCookies = false,
        ConnectTimeout = TimeSpan.FromSeconds(15),
        PooledConnectionLifetime = TimeSpan.FromMinutes(5)
    });
    private static readonly SemaphoreSlim InstallLock = new(1);

    internal static async Task InstallAsync(SpeechFiles files, string target, IProgress<int> progress, CancellationToken ct)
    {
        await InstallLock.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (!await files.VerifyAsync(target, ct).ConfigureAwait(false))
                await DownloadAsync(files, target, progress, ct).ConfigureAwait(false);
            progress.Report(100);
        }
        finally { InstallLock.Release(); }
    }

    private static async Task DownloadAsync(SpeechFiles files, string target, IProgress<int> progress, CancellationToken ct)
    {
        var staging = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
        Directory.CreateDirectory(staging);
        try
        {
            var package = SpeechFiles.RuntimePackage;
            int total = package.Size + files.Models.Sum(f => f.Size);
            int received = 0, last = -1;
            void Advance(int bytes)
            {
                received += bytes;
                var percent = (int)(received * 99L / total);
                if (percent == last) return;
                last = percent;
                progress.Report(percent);
            }
            Advance(0);
            await FetchAsync(SpeechFiles.RuntimeBase, package, staging, Advance, ct).ConfigureAwait(false);
            using (var archive = ZipFile.OpenRead(Path.Combine(staging, package.Name)))
            {
                foreach (var library in SpeechFiles.Libraries)
                {
                    var entry = archive.GetEntry("runtimes/win-x64/native/" + library.Name);
                    if (entry?.Length != library.Size) throw CorruptFile();
                    await using var input = entry.Open();
                    await using var output = File.Create(Path.Combine(staging, library.Name));
                    await input.CopyToAsync(output, ct).ConfigureAwait(false);
                }
            }
            File.Delete(Path.Combine(staging, package.Name));
            foreach (var library in SpeechFiles.Libraries)
                if (!await library.VerifyAsync(staging, ct).ConfigureAwait(false)) throw CorruptFile();
            foreach (var file in files.Models)
            {
                // Repairing a missing token file must not require another large model download.
                if (await file.VerifyAsync(target, ct).ConfigureAwait(false)) Advance(file.Size);
                else await FetchAsync(files.ModelBase, file, staging, Advance, ct).ConfigureAwait(false);
            }
            ct.ThrowIfCancellationRequested();
            if (!Directory.Exists(target))
                Directory.Move(staging, target);
            else
            {
                // Repair only our own files. Never remove an existing cache directory.
                foreach (var file in files.Installed)
                {
                    if (await file.VerifyAsync(target, ct).ConfigureAwait(false)) continue;
                    File.Move(Path.Combine(staging, file.Name), Path.Combine(target, file.Name), true);
                }
            }
        }
        finally
        {
            if (Directory.Exists(staging)) Directory.Delete(staging, true);
        }
    }

    private static async Task FetchAsync(string source, SpeechFile file, string folder, Action<int> advance,
        CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromMinutes(10));
        using var response = await Http.GetAsync(source + file.Name, HttpCompletionOption.ResponseHeadersRead,
            timeout.Token).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        if (response.Content.Headers.ContentLength is long size && size != file.Size) throw CorruptFile();
        await using (var input = await response.Content.ReadAsStreamAsync(timeout.Token).ConfigureAwait(false))
        await using (var output = File.Create(Path.Combine(folder, file.Name)))
        {
            var buffer = new byte[64 * 1024];
            int read;
            while ((read = await input.ReadAsync(buffer, timeout.Token).ConfigureAwait(false)) > 0)
            {
                if (output.Position + read > file.Size) throw CorruptFile();
                await output.WriteAsync(buffer.AsMemory(0, read), timeout.Token).ConfigureAwait(false);
                advance(read);
            }
        }
        if (!await file.VerifyAsync(folder, ct).ConfigureAwait(false)) throw CorruptFile();
    }

    private static InvalidOperationException CorruptFile() =>
        new("转写组件校验失败，请检查网络后重新安装。");
}
