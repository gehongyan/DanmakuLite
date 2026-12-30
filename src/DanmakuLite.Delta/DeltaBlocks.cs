using ZstdSharp;

namespace DanmakuLite.Delta;

/// <summary>每块独立引用旧文件同偏移附近的内容。长度为零代表原样复制，绝不分配整份程序大小的缓冲区。</summary>
internal static class DeltaBlocks
{
    private const int BlockSize = 4 * 1024 * 1024;
    private const int Padding = 128 * 1024;
    private const int EncodingOverhead = 65536;

    internal static void Encode(BinaryWriter patch, Stream? basis, Stream target, CancellationToken token)
    {
        using Compressor compressor = new(9);
        byte[] raw = GC.AllocateUninitializedArray<byte>((int)Math.Min(target.Length, BlockSize));
        byte[] encoded = GC.AllocateUninitializedArray<byte>(raw.Length + EncodingOverhead);
        byte[] dictionary = [];
        while (target.Position < target.Length)
        {
            token.ThrowIfCancellationRequested();
            long position = target.Position;
            int length = (int)Math.Min(target.Length - position, BlockSize);
            target.ReadExactly(raw, 0, length);
            dictionary = ReadDictionary(basis, position, dictionary, out int start);
            if (dictionary.Length >= start + length
                && raw.AsSpan(0, length).SequenceEqual(dictionary.AsSpan(start, length)))
            {
                patch.Write(0);
                continue;
            }

            compressor.RefPrefix(dictionary.Length > 0 ? dictionary : null);
            int used = compressor.Wrap(raw, 0, length, encoded, 0, encoded.Length);
            patch.Write(used);
            patch.Write(encoded, 0, used);
        }
    }

    internal static void Decode(
        BinaryReader patch,
        Stream? basis,
        Stream target,
        long size,
        CancellationToken token)
    {
        using Decompressor decoder = new();
        byte[] raw = GC.AllocateUninitializedArray<byte>((int)Math.Min(size, BlockSize));
        byte[] encoded = GC.AllocateUninitializedArray<byte>(raw.Length + EncodingOverhead);
        byte[] dictionary = [];
        while (target.Position < size)
        {
            token.ThrowIfCancellationRequested();
            int length = (int)Math.Min(size - target.Position, BlockSize);
            int used = patch.ReadInt32();
            if (used < 0 || used > length + EncodingOverhead)
            {
                throw new InvalidDataException("增量块过大。");
            }
            dictionary = ReadDictionary(basis, target.Position, dictionary, out int start);
            if (used == 0)
            {
                if (dictionary.Length < start + length)
                {
                    throw new InvalidDataException("缺少原始数据块。");
                }
                target.Write(dictionary, start, length);
                continue;
            }

            patch.BaseStream.ReadExactly(encoded, 0, used);
            try
            {
                decoder.RefPrefix(dictionary.Length > 0 ? dictionary : null);
                int written = decoder.Unwrap(encoded, 0, used, raw, 0, length);
                if (written != length)
                {
                    throw new InvalidDataException("增量块长度不正确。");
                }
            }
            catch (ZstdException error)
            {
                throw new InvalidDataException("增量数据解压失败。", error);
            }
            target.Write(raw, 0, length);
        }
    }

    private static byte[] ReadDictionary(Stream? basis, long position, byte[] buffer, out int start)
    {
        start = (int)Math.Min(position, Padding);
        long offset = position - start;
        if (basis == null || offset >= basis.Length)
        {
            return [];
        }

        int length = (int)Math.Min(basis.Length - offset, start + BlockSize + Padding);
        // 中间的整块复用同一份前缀缓冲，首尾块按有效长度单独分配。
        byte[] dictionary = buffer.Length == length ? buffer : GC.AllocateUninitializedArray<byte>(length);
        basis.Position = offset;
        basis.ReadExactly(dictionary);
        return dictionary;
    }
}
