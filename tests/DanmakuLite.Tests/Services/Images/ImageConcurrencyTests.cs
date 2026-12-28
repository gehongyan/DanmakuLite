using System.IO;
using System.Net.Http;
using DanmakuLite.Services.Images;

namespace DanmakuLite.Tests.Services.Images;

public sealed class ImageConcurrencyTests : IDisposable
{
    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(5);
    private static readonly Uri Picture = new("https://i0.hdslb.com/stream/emoji.png");
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("DanmakuLite-Simultaneous-");
    private readonly ImageDiskCache _disk;

    public ImageConcurrencyTests() => _disk = new ImageDiskCache(_root.FullName);

    private static TaskCompletionSource Signal() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    private static Task<string?> FetchAsync(CdnImageLoader loader, CancellationToken token = default) =>
        loader.FetchAsync(Picture, () => null, stream => stream.ReadByte() == 42 ? "image" : null, token);

    [Fact]
    public async Task OneHundredOverlappingRowsShareOneDownloadWhenTheFirstRowIsRecycled()
    {
        TaskCompletionSource started = Signal();
        TaskCompletionSource respond = Signal();
        ImageHandler handler = new(async (_, token) =>
        {
            started.TrySetResult();
            await respond.Task.WaitAsync(Deadline, token);
            return ImageHandler.Image([42]);
        });
        using HttpClient client = new(handler);
        CdnImageLoader loader = new(client, _disk);
        using CancellationTokenSource firstRow = new();
        Task<string?> first = FetchAsync(loader, firstRow.Token);
        await started.Task.WaitAsync(Deadline);
        Task<string?>[] waiting = Enumerable.Range(1, 99).Select(_ => FetchAsync(loader)).ToArray();
        firstRow.Cancel();
        Assert.Null(await first.WaitAsync(Deadline));
        respond.SetResult();
        string?[] images = await Task.WhenAll(waiting).WaitAsync(Deadline);
        Assert.All(images, image => Assert.Equal("image", image));
        Assert.Equal(1, handler.Count);
        Assert.Equal(1, await _disk.GetSizeAsync(default));
    }

    [Fact]
    public async Task RecyclingTheLastRowCancelsTransportWithoutSuppressingTheNextRequest()
    {
        TaskCompletionSource started = Signal();
        TaskCompletionSource canceled = Signal();
        ImageHandler handler = new(async (count, token) =>
        {
            if (count == 1)
            {
                using CancellationTokenRegistration registration = token.Register(() => canceled.TrySetResult());
                started.SetResult();
                await Task.Delay(Deadline, token);
            }
            return ImageHandler.Image([42]);
        });
        using HttpClient client = new(handler);
        CdnImageLoader loader = new(client, _disk);
        using CancellationTokenSource row = new();
        Task<string?> first = FetchAsync(loader, row.Token);
        await started.Task.WaitAsync(Deadline);
        row.Cancel();
        Assert.Null(await first.WaitAsync(Deadline));
        await canceled.Task.WaitAsync(Deadline);
        Assert.Equal("image", await FetchAsync(loader));
        Assert.Equal(2, handler.Count);
    }

    [Fact]
    public async Task ClearingWhileAnOldRequestCompletesDoesNotReplaceTheNewResult()
    {
        TaskCompletionSource started = Signal();
        TaskCompletionSource respond = Signal();
        ImageHandler handler = new(async (count, _) =>
        {
            if (count == 1)
            {
                started.SetResult();
                await respond.Task.WaitAsync(Deadline);
                return ImageHandler.Image([42, 1]);
            }
            return ImageHandler.Image([42, 2]);
        });
        using HttpClient client = new(handler);
        CdnImageLoader loader = new(client, _disk);
        Task<string?> old = FetchAsync(loader);
        await started.Task.WaitAsync(Deadline);
        Assert.Equal(0, await loader.ClearAsync(default));
        Assert.Equal("image", await FetchAsync(loader).WaitAsync(Deadline));
        respond.SetResult();
        Assert.Null(await old.WaitAsync(Deadline));
        Assert.Equal(2, handler.Count);
        Assert.Equal(new byte[] { 42, 2 },
            await _disk.ReadAsync(new ImageCacheKey(Picture, false), _disk.Generation, default));
    }

    [Fact]
    public async Task ClearingAlsoForgetsRecentFailures()
    {
        ImageHandler handler = new((count, _) => Task.FromResult(
            ImageHandler.Image(count == 1 ? [9] : [42])));
        using HttpClient client = new(handler);
        CdnImageLoader loader = new(client, _disk);
        Assert.Null(await FetchAsync(loader));
        Assert.Null(await FetchAsync(loader));
        Assert.Equal(1, handler.Count);
        Assert.Equal(0, await loader.ClearAsync(default));
        Assert.Equal("image", await FetchAsync(loader));
        Assert.Equal(2, handler.Count);
    }

    [Fact]
    public async Task FirstResponseCanDecodeWhileDistinctImagesAreQueuedBehindThreeDownloads()
    {
        TaskCompletionSource full = Signal();
        TaskCompletionSource release = Signal();
        TaskCompletionSource first = Signal();
        TaskCompletionSource decoded = Signal();
        ImageHandler handler = new(async (count, token) =>
        {
            if (count == 3)
            {
                full.SetResult();
            }

            await (count == 1 ? first : release).Task.WaitAsync(Deadline, token);
            return ImageHandler.Image([42]);
        });
        using HttpClient client = new(handler);
        CdnImageLoader loader = new(client, _disk);
        Task<string?>[] requests = Enumerable.Range(0, 12).Select(i => loader.FetchAsync<string>(
            new Uri(Picture, $"{i}.png"), () => null, _ =>
            {
                decoded.TrySetResult();
                return "image";
            }, default)).ToArray();
        try
        {
            await full.Task.WaitAsync(Deadline);
            Assert.Equal(3, handler.Count);
            first.SetResult();
            await decoded.Task.WaitAsync(Deadline);
            Assert.InRange(handler.Count, 3, 4);
        }
        finally
        {
            release.TrySetResult();
        }
        Assert.All(await Task.WhenAll(requests).WaitAsync(Deadline), image => Assert.Equal("image", image));
        Assert.Equal(12, handler.Count);
    }

    public void Dispose() => _root.Delete(recursive: true);
}
