namespace DanmakuLite.Services.Images;

// 同一份压缩数据可以分别解码为预览和缩略图。只有第一个成功解码的使用者需要写磁盘。
internal sealed class ImagePayload(byte[] bytes, bool fromDisk, bool canStore)
{
    private int _canStore = canStore ? 1 : 0;

    internal byte[] Bytes { get; } = bytes;
    internal bool FromDisk { get; } = fromDisk;

    internal bool TryReserveWrite() => Interlocked.Exchange(ref _canStore, 0) != 0;
}
