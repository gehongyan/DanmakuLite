using System.IO;

namespace DanmakuLite.Tests.Updates;

internal sealed class InterruptedDownload(byte[] content, CancellationTokenSource? stop = null) : MemoryStream(content)
{
    public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        if (Position != 0)
        {
            if (stop == null)
            {
                throw new IOException("连接中断");
            }
            stop.Cancel();
        }

        return base.ReadAsync(buffer[..Math.Min(buffer.Length, 3)], cancellationToken);
    }
}
