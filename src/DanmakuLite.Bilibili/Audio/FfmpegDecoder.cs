using System.ComponentModel;
using System.Diagnostics;
using DanmakuLite.Bilibili.Api;

namespace DanmakuLite.Bilibili.Audio;

internal sealed class FfmpegDecoder
{
    private readonly string _executable;

    internal FfmpegDecoder(string? preferred = null)
    {
        _executable = FfmpegLocator.Find(preferred)
            ?? throw new BilibiliException(-1, "未找到 FFmpeg，请在设置中选择 ffmpeg.exe。");
    }

    private ProcessStartInfo CreateStartInfo()
    {
        var info = new ProcessStartInfo(_executable)
        {
            WorkingDirectory = Path.GetDirectoryName(_executable),
            CreateNoWindow = true,
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        info.Environment.Remove("FFREPORT");
        // No URL, user input, or credentials reach the child. Both endpoints are anonymous pipes.
        string[] arguments =
        [
            "-hide_banner", "-loglevel", "error", "-nostdin",
            "-protocol_whitelist", "pipe", "-f", "flv", "-analyzeduration", "1000000",
            "-probesize", "524288", "-i", "pipe:0", "-map", "0:a:0", "-vn", "-sn", "-dn",
            "-ac", "1", "-ar", "16000", "-c:a", "pcm_s16le", "-f", "s16le", "pipe:1"
        ];
        foreach (var argument in arguments) info.ArgumentList.Add(argument);
        return info;
    }

    internal async Task RunAsync(Stream input, Func<Stream, CancellationToken, Task> consumePcm,
        CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var process = new Process { StartInfo = CreateStartInfo() };
        try
        {
            process.Start();
        }
        catch (Win32Exception)
        {
            throw new BilibiliException(-1, "无法启动 FFmpeg，请在设置中检查所选的 ffmpeg.exe。");
        }

        using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
        using var registration = stop.Token.Register(() =>
        {
            try { if (!process.HasExited) process.Kill(); }
            catch (Exception ex) when (ex is InvalidOperationException or Win32Exception) { }
        });
        var drain = process.StandardError.BaseStream.CopyToAsync(Stream.Null, stop.Token);
        var feed = FeedAsync(input, process.StandardInput.BaseStream, stop);
        try
        {
            await consumePcm(process.StandardOutput.BaseStream, stop.Token).ConfigureAwait(false);
            stop.Token.ThrowIfCancellationRequested();
            if (feed.IsCompleted)
            {
                await feed.ConfigureAwait(false);
                await process.WaitForExitAsync(stop.Token).ConfigureAwait(false);
            }
            if (process.HasExited && process.ExitCode != 0)
                throw new BilibiliException(-1, "无法解码直播间语音，请确认直播间正在播出。");
        }
        catch (Exception ex) when (ex is IOException or HttpRequestException or OperationCanceledException)
        {
            ct.ThrowIfCancellationRequested();
            if (stop.IsCancellationRequested) throw new BilibiliException(-1, "接收直播间语音超时，请稍后重试。");
            throw new BilibiliException(-1, "直播间语音流已中断，请重试。");
        }
        finally
        {
            await stop.CancelAsync().ConfigureAwait(false);
            await Task.WhenAll(feed, drain, process.WaitForExitAsync())
                .WaitAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }
    }

    private static async Task FeedAsync(Stream source, Stream pipe, CancellationTokenSource stop)
    {
        await using (pipe.ConfigureAwait(false))
        {
            var buffer = new byte[32 * 1024];
            while (true)
            {
                stop.CancelAfter(TimeSpan.FromSeconds(30));
                int count = await source.ReadAsync(buffer, stop.Token).ConfigureAwait(false);
                if (count == 0) return;
                await pipe.WriteAsync(buffer.AsMemory(0, count), stop.Token).ConfigureAwait(false);
            }
        }
    }
}
