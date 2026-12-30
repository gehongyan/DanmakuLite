using System.Security.Cryptography;
using System.Text;

namespace DanmakuLite.Delta;

/// <summary>文件名只能从安装清单选取。每个差分包都能从指定旧版直接还原最终版。</summary>
internal static class DeltaPackage
{
    private static ReadOnlySpan<byte> Magic => "DMLDELTA\x01"u8;

    internal static bool HasHeader(Stream input)
    {
        Span<byte> header = stackalloc byte[Magic.Length];
        return input.ReadAtLeast(header, header.Length, false) == header.Length && header.SequenceEqual(Magic);
    }

    internal static void Create(string basis, string target, Stream output, CancellationToken token)
    {
        string[] previous = PackageFiles.List(basis);
        string[] files = PackageFiles.List(target);
        using BinaryWriter writer = new(output, Encoding.UTF8, true);
        writer.Write(Magic);
        writer.Write(files.Length);
        foreach (string name in files)
        {
            token.ThrowIfCancellationRequested();
            using FileStream? old = previous.Contains(name) ? PackageFiles.Open(basis, name) : null;
            using FileStream next = PackageFiles.Open(target, name);
            byte[] from = old == null ? [] : PackageFiles.Digest(old, token);
            byte[] to = PackageFiles.Digest(next, token);
            writer.Write(name);
            writer.Write(next.Length);
            writer.Write((byte)from.Length);
            writer.Write(from);
            writer.Write(to);
            if (!from.AsSpan().SequenceEqual(to))
            {
                next.Position = 0;
                DeltaBlocks.Encode(writer, old, next, token);
            }
        }
    }

    // 调用方在校验签名和补丁 SHA-256 后将同一个只读流交给这里。永远不写入当前运行目录。
    internal static void Apply(
        string basis,
        string target,
        Stream input,
        string executable,
        CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        string[] previous = PackageFiles.List(basis);
        PackageFiles.CheckDirectory(target);
        if (Directory.EnumerateFileSystemEntries(target).Any())
        {
            throw new InvalidDataException("备用目录非空。");
        }

        using BinaryReader reader = new(input, Encoding.UTF8, true);
        if (!HasHeader(input))
        {
            throw new InvalidDataException("不支持此增量格式。");
        }
        int count = reader.ReadInt32();
        if (count < 1 || count > PackageFiles.Names.Count)
        {
            throw new InvalidDataException("增量文件数不正确。");
        }

        HashSet<string> files = new(StringComparer.OrdinalIgnoreCase);
        long remaining = PackageFiles.MaxSize;
        for (int i = 0; i < count; i++)
        {
            token.ThrowIfCancellationRequested();
            int length = reader.ReadByte();
            if (length is < 1 or > 100)
            {
                throw new InvalidDataException("程序文件名长度不正确。");
            }
            string name = Encoding.ASCII.GetString(reader.ReadBytes(length));
            long size = reader.ReadInt64();
            if (!PackageFiles.Names.Contains(name, StringComparer.Ordinal) || !files.Add(name)
                || size < 0 || size > remaining
                || name.EndsWith(".exe", StringComparison.Ordinal) && name != executable)
            {
                throw new InvalidDataException("增量文件清单不正确。");
            }
            remaining -= size;
            using FileStream? old = previous.Contains(name) ? PackageFiles.Open(basis, name) : null;
            Restore(reader, old, Path.Combine(target, name), size, token);
        }

        if (!files.Contains(executable) || input.ReadByte() != -1)
        {
            throw new InvalidDataException("增量包不完整或有多余数据。");
        }
    }

    private static void Restore(
        BinaryReader reader,
        Stream? old,
        string path,
        long size,
        CancellationToken token)
    {
        if (reader.ReadByte() != (old == null ? 0 : SHA256.HashSizeInBytes))
        {
            throw new InvalidDataException("本机文件与补丁基准不一致。");
        }

        byte[] from = old == null ? [] : reader.ReadBytes(SHA256.HashSizeInBytes);
        byte[] to = reader.ReadBytes(SHA256.HashSizeInBytes);
        if (to.Length != SHA256.HashSizeInBytes
            || old != null && !PackageFiles.Digest(old, token).AsSpan().SequenceEqual(from))
        {
            throw new InvalidDataException("本机程序文件校验失败。");
        }

        using FileStream file = new(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 65536);
        if (old != null && from.AsSpan().SequenceEqual(to))
        {
            old.Position = 0;
            old.CopyTo(file);
        }
        else
        {
            DeltaBlocks.Decode(reader, old, file, size, token);
        }

        file.Flush(true);
        file.Position = 0;
        if (file.Length != size || !PackageFiles.Digest(file, token).AsSpan().SequenceEqual(to))
        {
            throw new InvalidDataException("还原后的程序文件校验失败。");
        }
    }
}
