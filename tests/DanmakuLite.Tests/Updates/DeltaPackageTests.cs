using System.Buffers.Binary;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using DanmakuLite.Delta;
using static DanmakuLite.Tests.Updates.DeltaWorkspace;

namespace DanmakuLite.Tests.Updates;

public sealed class DeltaPackageTests
{
    [Fact]
    public void ShiftedBlocksAndBoundaryCopiesRestoreExactBytesWithoutTouchingRunningFiles()
    {
        using DeltaWorkspace work = new();
        const int block = 4 * 1024 * 1024;
        byte[] previous = new byte[3 * block + 800];
        RandomNumberGenerator.Fill(previous);
        byte[] target = new byte[previous.Length + 47];
        previous.AsSpan(0, block + 1).CopyTo(target);
        previous.AsSpan(block + 1).CopyTo(target.AsSpan(block + 48));
        target[2 * block + 50] ^= 1;
        File.WriteAllBytes(Path.Combine(work.Source, Client), previous);
        File.WriteAllBytes(Path.Combine(work.Target, Client), target);
        File.WriteAllText(Path.Combine(work.Source, "LICENSE"), "shared");
        File.WriteAllText(Path.Combine(work.Target, "LICENSE"), "shared");
        File.WriteAllText(Path.Combine(work.Source, "vcruntime140_cor3.dll"), "obsolete");
        File.WriteAllText(Path.Combine(work.Target, "THIRD-PARTY-NOTICES.txt"), "added");
        byte[] patch = work.Patch();
        Assert.True(patch.Length < block / 4);
        work.Apply(patch);
        Assert.Equal(PackageFiles.List(work.Target), PackageFiles.List(work.Standby));
        foreach (string file in PackageFiles.List(work.Target))
        {
            using FileStream expected = File.OpenRead(Path.Combine(work.Target, file));
            using FileStream restored = File.OpenRead(Path.Combine(work.Standby, file));
            Assert.Equal(SHA256.HashData(expected), SHA256.HashData(restored));
        }
        using FileStream running = File.OpenRead(Path.Combine(work.Source, Client));
        Assert.Equal(SHA256.HashData(previous), SHA256.HashData(running));
    }

    [Theory]
    [InlineData("magic")]
    [InlineData("count")]
    [InlineData("path")]
    [InlineData("executable")]
    [InlineData("length")]
    [InlineData("header")]
    [InlineData("hash")]
    [InlineData("block")]
    [InlineData("zstd")]
    [InlineData("trailing")]
    [InlineData("basis")]
    [InlineData("missing")]
    public void RefusesInconsistentAndMalformedPatches(string variant)
    {
        using DeltaWorkspace work = new();
        byte[] bytes = work.Patch();
        const int count = 9;
        const int name = count + sizeof(int) + 1;
        int size = name + Client.Length;
        int hashSize = size + sizeof(long);
        int block = hashSize + 1 + 2 * SHA256.HashSizeInBytes;
        string running = Path.Combine(work.Source, Client);
        switch (variant)
        {
            case "magic":
                bytes[8] = 42;
                break;
            case "count":
                BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(count), 5000);
                break;
            case "path":
                Encoding.ASCII.GetBytes("../").CopyTo(bytes, name);
                break;
            case "executable":
                File.Move(Path.Combine(work.Target, Client), Path.Combine(work.Target, "DanmakuLite.Avalonia.exe"));
                bytes = work.Patch();
                break;
            case "length":
                BinaryPrimitives.WriteInt64LittleEndian(bytes.AsSpan(size), PackageFiles.MaxSize + 1);
                break;
            case "header":
                bytes[hashSize] = 31;
                break;
            case "hash":
                bytes[hashSize + 1 + SHA256.HashSizeInBytes] ^= 1;
                break;
            case "block":
                BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(block), int.MaxValue);
                break;
            case "zstd":
                bytes[block + sizeof(int)] ^= 1;
                break;
            case "trailing":
                bytes = [.. bytes, 0];
                break;
            case "basis":
                File.WriteAllText(running, "modified");
                break;
            case "missing":
                File.Delete(running);
                File.WriteAllText(Path.Combine(work.Source, "LICENSE"), "unmodified");
                break;
        }
        Assert.Throws<InvalidDataException>(() => work.Apply(bytes));
        if (variant != "missing")
        {
            Assert.Equal(variant == "basis" ? "modified" : "original", File.ReadAllText(running));
        }
    }

    [Fact]
    public void TruncatedOrCancelledUpdatesDoNotModifySource()
    {
        using DeltaWorkspace work = new();
        byte[] patch = work.Patch();
        Assert.Throws<OperationCanceledException>(() => work.Apply(patch, new CancellationToken(true)));
        Assert.Empty(Directory.EnumerateFiles(work.Standby));
        Assert.Throws<EndOfStreamException>(() => work.Apply(patch[..^1]));
        Assert.Equal("original", File.ReadAllText(Path.Combine(work.Source, Client)));
        PackageFiles.ClearInactive(work.Standby);
        work.Apply(patch);
        Assert.Equal("updated", File.ReadAllText(Path.Combine(work.Standby, Client)));
    }

    [Theory]
    [InlineData("extra.bin")]
    [InlineData("LICENSE")]
    public void CleanupNeverDeletesAnUnknownFileOrDirectory(string name)
    {
        using DeltaWorkspace work = new();
        string running = Path.Combine(work.Standby, Client);
        File.WriteAllText(running, "keep too");
        string extra = Path.Combine(work.Standby, name);
        if (name == "LICENSE")
        {
            Directory.CreateDirectory(extra);
        }
        else
        {
            File.WriteAllText(extra, "user data");
        }

        Assert.Throws<InvalidDataException>(() => PackageFiles.ClearInactive(work.Standby));
        Assert.True(Path.Exists(extra));
        Assert.Equal("keep too", File.ReadAllText(running));
        Assert.Throws<InvalidDataException>(() => work.Apply(work.Patch()));
    }

    [Fact]
    public void DuplicateEntriesAreRejected()
    {
        using DeltaWorkspace work = new();
        byte[] patch = work.Patch();
        byte[] duplicate = [.. patch, .. patch[13..]];
        BinaryPrimitives.WriteInt32LittleEndian(duplicate.AsSpan(9), 2);
        Assert.Throws<InvalidDataException>(() => work.Apply(duplicate));
    }
}
