namespace DanmakuLite.Speech.Installation;

// 一次安装共用进度与临时目录，下载请求与直播间账号隔离。
internal sealed class SpeechDownload(string staging, long total, IProgress<int> progress)
{
    private const int BufferSize = 64 * 1024;
    private static readonly HttpClient Http = new(new SocketsHttpHandler
    {
        UseCookies = false,
        ConnectTimeout = TimeSpan.FromSeconds(15),
        PooledConnectionLifetime = TimeSpan.FromMinutes(5)
    });

    private long _received;
    private int _reported = -1;

    internal void Advance(int bytes)
    {
        _received += bytes;
        // 只有安装器将通过校验的文件放到目标位置后才报告 100%。
        int percent = (int)(_received * 99 / total);
        if (_reported == percent)
        {
            return;
        }

        _reported = percent;
        progress.Report(percent);
    }

    internal async Task FetchAsync(string source, SpeechFile file, CancellationToken ct)
    {
        using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromMinutes(10));
        using HttpResponseMessage response = await Http.GetAsync(
            source + file.Name,
            HttpCompletionOption.ResponseHeadersRead,
            timeout.Token).ConfigureAwait(false);

        response.EnsureSuccessStatusCode();
        if (response.Content.Headers.ContentLength is { } size && size != file.Size)
        {
            throw SpeechFile.CorruptFile();
        }

        await using Stream input = await response.Content.ReadAsStreamAsync(timeout.Token).ConfigureAwait(false);
        await SaveAsync(input, file, timeout.Token).ConfigureAwait(false);
        await file.VerifyOrThrowAsync(staging, ct).ConfigureAwait(false);
    }

    internal async Task SaveAsync(Stream input, SpeechFile file, CancellationToken ct)
    {
        await using FileStream output = File.Create(Path.Combine(staging, file.Name));
        byte[] buffer = new byte[BufferSize];
        int read;
        while ((read = await input.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
        {
            if (output.Position + read > file.Size)
            {
                throw SpeechFile.CorruptFile();
            }

            await output.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(false);
            Advance(read);
        }
    }
}
