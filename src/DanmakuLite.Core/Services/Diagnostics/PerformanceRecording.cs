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
        string? pending = null;
        do
        {
            await using StreamWriter writer = _files.Create();
            await writer.WriteLineAsync(PerformanceCsv.Header).ConfigureAwait(false);
            await writer.FlushAsync().ConfigureAwait(false);
            long headerSize = writer.BaseStream.Position;
            while (pending != null || await reader.WaitToReadAsync().ConfigureAwait(false))
            {
                pending ??= PerformanceCsv.Format(await reader.ReadAsync().ConfigureAwait(false));
                long bytes = writer.Encoding.GetByteCount(pending) + writer.Encoding.GetByteCount(writer.NewLine);
                if (headerSize + bytes > _files.FileLimit)
                {
                    throw new IOException("一条性能记录超过单文件上限。");
                }
                if (writer.BaseStream.Position + bytes > _files.FileLimit)
                {
                    break;
                }

                await writer.WriteLineAsync(pending).ConfigureAwait(false);
                await writer.FlushAsync().ConfigureAwait(false);
                pending = null;
            }
        }
        while (pending != null);
    }
}
