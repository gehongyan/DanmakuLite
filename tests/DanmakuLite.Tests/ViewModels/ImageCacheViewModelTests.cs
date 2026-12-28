using System.IO;
using DanmakuLite.ViewModels.Settings;

namespace DanmakuLite.Tests.ViewModels;

public sealed class ImageCacheViewModelTests
{
    [Theory]
    [InlineData(0, "0 B")]
    [InlineData(1023, "1023 B")]
    [InlineData(1024, "1 KiB")]
    [InlineData(128 * 1024 * 1024, "128 MiB")]
    public async Task UsageReflectsDiskBytes(long bytes, string display)
    {
        ImageCacheViewModel cache = new(_ => Task.FromResult(bytes), _ => throw new InvalidOperationException());
        await cache.RefreshAsync();
        Assert.Equal(display, cache.Status);
    }

    [Fact]
    public async Task ClearingSupersedesPendingSizeAndPreventsReentry()
    {
        TaskCompletionSource<long> pendingSize = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource<long> pendingClear = new(TaskCreationOptions.RunContinuationsAsynchronously);
        int reads = 0;
        int clears = 0;
        CancellationToken measurement = default;
        ImageCacheViewModel cache = new(token =>
        {
            reads++;
            measurement = token;
            return pendingSize.Task;
        }, _ =>
        {
            clears++;
            return pendingClear.Task;
        });

        Task first = cache.RefreshAsync();
        await cache.RefreshAsync();
        Task cleaning = cache.ClearAsync();
        Assert.True(measurement.IsCancellationRequested);
        Assert.True(cache.IsClearing);
        await cache.ClearAsync();
        await cache.RefreshAsync();
        Assert.Equal(1, reads);
        Assert.Equal(1, clears);

        pendingClear.SetResult(0);
        await cleaning;
        Assert.False(cache.IsClearing);
        pendingSize.SetResult(42);
        await first;
        Assert.Equal("已清除 · 0 B", cache.Status);
    }

    [Fact]
    public async Task UnavailableCacheCanBeRetriedAndPartialClearShowsRemainingSpace()
    {
        int attempt = 0;
        ImageCacheViewModel cache = new(_ => throw new UnauthorizedAccessException("private path"),
            _ => ++attempt switch
            {
                1 => throw new IOException("private path"),
                2 => Task.FromCanceled<long>(new CancellationToken(true)),
                3 => Task.FromResult(2048L),
                _ => Task.FromResult(0L)
            });
        await cache.RefreshAsync();
        Assert.Equal("无法读取占用", cache.Status);
        for (int i = 0; i < 2; i++)
        {
            await cache.ClearAsync();
            Assert.Equal("清除失败，请重试", cache.Status);
            Assert.False(cache.IsClearing);
        }
        await cache.ClearAsync();
        Assert.Equal("剩余 2 KiB", cache.Status);
        await cache.ClearAsync();
        Assert.Equal("已清除 · 0 B", cache.Status);
    }
}
