using System.Buffers;

namespace DanmakuLite.Bilibili.Protocol;

// 每个读取方独占一块缓冲区，扩容或释放后旧切片失效。容量不能代替协议长度限制。
internal sealed class PacketBuffer : IDisposable
{
    private byte[]? _bytes = ArrayPool<byte>.Shared.Rent(16 * 1024);

    internal Memory<byte> Writable(int written, int limit)
    {
        ObjectDisposedException.ThrowIf(_bytes == null, this);
        if (written == _bytes.Length && written < limit)
        {
            byte[] next = ArrayPool<byte>.Shared.Rent(Math.Min(limit, written * 2));
            _bytes.AsSpan().CopyTo(next);
            ArrayPool<byte>.Shared.Return(_bytes, clearArray: true);
            _bytes = next;
        }

        return _bytes.AsMemory(written, Math.Min(_bytes.Length, limit) - written);
    }

    internal ReadOnlyMemory<byte> Written(int length)
    {
        ObjectDisposedException.ThrowIf(_bytes == null, this);
        return _bytes.AsMemory(0, length);
    }

    public void Dispose()
    {
        if (_bytes == null)
        {
            return;
        }

        ArrayPool<byte>.Shared.Return(_bytes, clearArray: true);
        _bytes = null;
    }
}
