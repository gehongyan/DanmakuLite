using System.IO;
using DanmakuLite.Services.Images;

namespace DanmakuLite.Tests.Services.Images;

public sealed class ImageDiskCacheTests : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("DanmakuLite-Images-");

    private string Folder => Path.Combine(_root.FullName, "ImageCache");
    private string PathOf(ImageCacheKey key) => Path.Combine(Folder, key.Name);

    private static ImageCacheKey Key(string id, bool avatar = false) =>
        new(new Uri("https://i0.hdslb.com/" + id), avatar);

    [Fact]
    public async Task EmptyCacheDoesNotCreateFilesAndDoesNotRequireInternet()
    {
        ImageDiskCache disk = new(_root.FullName);
        Assert.Equal(0, await disk.GetSizeAsync(default));
        Assert.Null(await disk.ReadAsync(Key("none"), disk.Generation, default));
        Assert.Equal(0, await disk.ClearAsync(default));
        Assert.False(Directory.Exists(Folder));
    }

    [Fact]
    public async Task AnotherClientCanReadSavedDataWithoutStoringTheUrlOrItsQuery()
    {
        ImageDiskCache first = new(_root.FullName);
        ImageCacheKey key = Key("gift.png?ref=demo#preview");
        byte[] payload = [1, 2, 3];
        await first.SaveAsync(key, payload, first.Generation, default);
        string file = Assert.Single(Directory.EnumerateFiles(Folder));
        Assert.Matches("^[a-f0-9]{64}[.]img$", Path.GetFileName(file));
        Assert.Equal(payload, await File.ReadAllBytesAsync(file));

        ImageDiskCache second = new(_root.FullName);
        Assert.Equal(payload, await second.ReadAsync(Key("gift.png?ref=demo"), second.Generation, default));
        Assert.Null(await second.ReadAsync(Key("gift.png?ref=other"), second.Generation, default));
        Assert.Equal(payload.Length, await second.GetSizeAsync(default));
    }

    [Theory]
    [InlineData("bfs/face/a.jpg", false, 7)]
    [InlineData("other-face.png", true, 7)]
    [InlineData("gift.png", false, 30)]
    public async Task LifetimeIsMeasuredFromTheDownloadNotTheLastRead(string name, bool avatar, int days)
    {
        ImageDiskCache disk = new(_root.FullName);
        ImageCacheKey key = Key(name, avatar);
        await disk.SaveAsync(key, [42], disk.Generation, default);
        string path = PathOf(key);
        DateTime expiry = DateTime.UtcNow.AddDays(-days);
        File.SetLastWriteTimeUtc(path, expiry.AddHours(1));
        Assert.NotNull(await disk.ReadAsync(key, disk.Generation, default));
        Assert.Equal(expiry.AddHours(1), File.GetLastWriteTimeUtc(path));

        File.SetLastWriteTimeUtc(path, expiry);
        Assert.Null(await disk.ReadAsync(key, disk.Generation, default));
        Assert.False(File.Exists(path));
    }

    [Fact]
    public async Task ExpiredAndAbandonedFilesArePrunedBeforeRecentImages()
    {
        ImageDiskCache disk = new(_root.FullName, capacity: 6, maxFiles: 3);
        Directory.CreateDirectory(Folder);
        string expired = PathOf(Key("old", true));
        string staging = Path.Combine(Folder, $"{Guid.NewGuid():N}.part");
        foreach (string name in new[] { expired, staging })
        {
            await File.WriteAllBytesAsync(name, [0, 1]);
            File.SetLastWriteTimeUtc(name, DateTime.UtcNow.AddDays(-9));
        }

        await disk.SaveAsync(Key("new"), [3, 4, 5], disk.Generation, default);
        Assert.False(File.Exists(expired));
        Assert.False(File.Exists(staging));
        Assert.Equal(3, await disk.GetSizeAsync(default));
    }

    [Theory]
    [InlineData(6, 100)]
    [InlineData(100, 2)]
    public async Task CountAndSizeLimitsEvictOlderFiles(int bytes, int count)
    {
        ImageDiskCache disk = new(_root.FullName, bytes, count);
        await disk.SaveAsync(Key("older"), [1, 2, 3], disk.Generation, default);
        await disk.SaveAsync(Key("recent"), [4, 5, 6], disk.Generation, default);
        File.SetLastAccessTimeUtc(PathOf(Key("older")), DateTime.UtcNow.AddDays(-2));
        await disk.SaveAsync(Key("next"), [7, 8, 9], disk.Generation, default);
        Assert.False(File.Exists(PathOf(Key("older"))));
        Assert.True(File.Exists(PathOf(Key("recent"))));
        Assert.True(File.Exists(PathOf(Key("next"))));
        Assert.Equal(6, await disk.GetSizeAsync(default));
    }

    [Fact]
    public async Task ClearingOnlyRemovesRecognizedImagesAndInvalidatesPendingWrites()
    {
        ImageDiskCache disk = new(_root.FullName);
        long before = disk.Generation;
        await disk.SaveAsync(Key("first"), [1], before, default);
        await disk.SaveAsync(Key("second", true), [2, 3], before, default);
        string nested = Directory.CreateDirectory(Path.Combine(Folder, "nested")).FullName;
        string[] untouched =
        [
            Path.Combine(_root.FullName, "settings.json"),
            Path.Combine(_root.FullName, "session.dat"),
            Path.Combine(Folder, "note.img"),
            Path.Combine(Folder, $"{new string('z', 64)}.face"),
            Path.Combine(nested, Key("unrelated").Name)
        ];
        foreach (string file in untouched)
        {
            await File.WriteAllTextAsync(file, "keep");
        }

        Assert.Equal(3, await disk.GetSizeAsync(default));
        Assert.Equal(0, await disk.ClearAsync(default));
        await disk.SaveAsync(Key("late"), [4], before, default);
        Assert.Equal(0, await disk.GetSizeAsync(default));
        Assert.All(untouched, file => Assert.Equal("keep", File.ReadAllText(file)));
        await disk.SaveAsync(Key("new"), [5], disk.Generation, default);
        Assert.Equal(1, await disk.GetSizeAsync(default));
    }

    [Fact]
    public async Task ClearingReportsBusyFilesButContinuesWithOthers()
    {
        ImageDiskCache disk = new(_root.FullName);
        await disk.SaveAsync(Key("busy"), [1, 2, 3], disk.Generation, default);
        await disk.SaveAsync(Key("available"), [4, 5], disk.Generation, default);
        using (File.Open(PathOf(Key("busy")), FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Assert.Equal(3, await disk.ClearAsync(default));
        }

        Assert.Equal(0, await disk.ClearAsync(default));
    }

    [Fact]
    public async Task EmptyOversizedAndFutureDatedImagesAreIgnored()
    {
        ImageDiskCache disk = new(_root.FullName);
        ImageCacheKey key = Key("bad");
        await disk.SaveAsync(key, [], disk.Generation, default);
        await disk.SaveAsync(key, new byte[CdnImages.MaxBytes + 1], disk.Generation, default);
        Assert.Equal(0, await disk.GetSizeAsync(default));
        Directory.CreateDirectory(Folder);
        using (FileStream file = File.Create(PathOf(key)))
        {
            file.SetLength(CdnImages.MaxBytes + 1);
        }
        Assert.Null(await disk.ReadAsync(key, disk.Generation, default));
        await File.WriteAllBytesAsync(PathOf(key), [1]);
        File.SetLastWriteTimeUtc(PathOf(key), DateTime.UtcNow.AddDays(1));
        Assert.Null(await disk.ReadAsync(key, disk.Generation, default));
    }

    public void Dispose() => _root.Delete(recursive: true);
}
