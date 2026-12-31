using System.IO;
using System.Threading.Channels;

namespace DanmakuLite.Services.Diagnostics;

// 只入队每五秒一行的聚合数据。磁盘持续阻塞时停止记录，不能让队列无限增长或阻塞界面。
internal sealed class PerformanceRecording
{
    private readonly Channel<PerformanceSample> _samples = Channel.CreateBounded<PerformanceSample>(
        new BoundedChannelOptions(12) { SingleReader = true });
    private readonly PerformanceFiles _files;

    internal PerformanceRecording(PerformanceFiles files)
    {
        _files = files;
        Completion = Task.Run(WriteAsync);
    }

    internal Task<string?> Completion { get; }

    internal void Append(PerformanceSample sample)
    {
        if (!_samples.Writer.TryWrite(sample))
        {
            _samples.Writer.TryComplete(new IOException("写入过慢"));
        }
    }

    internal void Finish() => _samples.Writer.TryComplete();

    private async Task<string?> WriteAsync()
    {
        try
        {
            await WriteFilesAsync().ConfigureAwait(false);
            return null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or NotSupportedException
            or System.Security.SecurityException or ArgumentException or ChannelClosedException)
        {
            return "性能记录已停止，请检查磁盘空间和目录权限。";
        }
        finally
        {
            _samples.Writer.TryComplete();
        }
    }

    private async Task WriteFilesAsync()
    {
        ChannelReader<PerformanceSample> reader = _samples.Reader;
        do
        {
            await using StreamWriter writer = _files.Create();
            await writer.WriteLineAsync(PerformanceCsv.Header).ConfigureAwait(false);
            await writer.FlushAsync().ConfigureAwait(false);
            while (await reader.WaitToReadAsync().ConfigureAwait(false))
            {
                if (writer.BaseStream.Position >= _files.FileLimit)
                {
                    break;
                }

                if (reader.TryRead(out PerformanceSample item))
                {
                    await writer.WriteLineAsync(PerformanceCsv.Format(item)).ConfigureAwait(false);
                    await writer.FlushAsync().ConfigureAwait(false);
                }
            }
        }
        while (await reader.WaitToReadAsync().ConfigureAwait(false));
    }
}
