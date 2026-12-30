using System.Buffers;
using System.IO;
using System.Security.Cryptography;

namespace DanmakuLite.Services.Downloads;

// 目标流由调用方独占，复制期间不关闭句柄。缺少 Content-Length 时仍以可信的预期长度为限。
internal static class PackageTransfer
{
    private const int BufferSize = 64 * 1024;

    internal static async Task CopyExactlyAsync(
        Stream input,
        Stream output,
        long size,
        Func<InvalidOperationException> corruptPackage,
        CancellationToken cancellationToken,
        IncrementalHash? hash = null,
        Func<IOException, InvalidOperationException>? readFailure = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(size);
        byte[] buffer = ArrayPool<byte>.Shared.Rent(BufferSize);
        try
        {
            long remaining = size;
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                int length = remaining < BufferSize ? (int)remaining + 1 : BufferSize;
                int read;
                try
                {
                    read = await input.ReadAsync(buffer.AsMemory(0, length), cancellationToken).ConfigureAwait(false);
                }
                catch (IOException error) when (readFailure != null && !cancellationToken.IsCancellationRequested)
                {
                    throw readFailure(error);
                }

                if (read == 0)
                {
                    if (remaining != 0)
                    {
                        throw corruptPackage();
                    }

                    return;
                }

                if (read > remaining)
                {
                    throw corruptPackage();
                }

                hash?.AppendData(buffer, 0, read);
                await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
                remaining -= read;
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }
}
