using DanmakuLite.Services.Images;
using DanmakuLite.Tests.Views;

namespace DanmakuLite.Tests.Services.Images;

[Collection(nameof(WpfCollection))]
public sealed class GiftAnimationCacheTests(WpfTestHost host)
{
    [Fact]
    public Task SharesOneTimelineAndStopsAtTheLastRelease() => host.RunAsync(() =>
    {
        int loads = 0;
        using GiftAnimationCache<string> cache = new((_, _) =>
        {
            loads++;
            return Task.FromResult<GiftFrames<string>?>(Frames());
        });
        Uri uri = Source(0);
        GiftTrack<string> first = Assert.IsType<GiftTrack<string>>(cache.Acquire(uri, Changed));
        for (int i = 0; i < 500; i++)
        {
            Assert.Same(first, cache.Acquire(uri, Changed));
            cache.Release(first, Changed);
        }

        Assert.Equal(1, loads);
        Assert.True(cache.Running);
        cache.Clear();
        Assert.NotNull(first.Current);
        cache.Release(first, Changed);
        Assert.False(cache.Running);
        Assert.Null(first.Current);
        Assert.NotSame(first, cache.Acquire(uri, Changed));
        Assert.Equal(2, loads);
    });

    [Fact]
    public Task EvictsIdleEntriesOnlyAndSkipsMissingOrStaticFrames() => host.RunAsync(() =>
    {
        using GiftAnimationCache<string> cache = new((_, _) => Task.FromResult<GiftFrames<string>?>(Frames()));
        GiftTrack<string>[] tracks = Enumerable.Range(0, 16)
            .Select(i => Assert.IsType<GiftTrack<string>>(cache.Acquire(Source(i), Changed))).ToArray();
        Assert.Null(cache.Acquire(Source(16), Changed));
        cache.Release(tracks[6], Changed);
        cache.Release(tracks[9], Changed);
        Assert.NotNull(cache.Acquire(Source(16), Changed));
        Assert.Null(tracks[6].Current);
        Assert.NotNull(tracks[9].Current);
        Assert.NotNull(tracks[0].Current);

        using GiftAnimationCache<string> still = new((uri, _) =>
        {
            GiftFrames<string> frames = new();
            if (uri == Source(0))
            {
                frames.Add("静态", 30);
            }
            return Task.FromResult<GiftFrames<string>?>(frames);
        });
        Assert.Equal("静态", still.Acquire(Source(0), Changed)?.Current);
        Assert.Null(still.Acquire(Source(1), Changed)?.Current);
        Assert.False(still.Running);
    });

    [Fact]
    public Task CancelsObsoleteRequestsWithoutOverwritingTheNextRow() => host.RunTaskAsync(async () =>
    {
        TaskCompletionSource<GiftFrames<string>?> pending = new(TaskCreationOptions.RunContinuationsAsynchronously);
        int loads = 0;
        using GiftAnimationCache<string> cache = new((_, _) =>
            ++loads == 1 ? pending.Task : Task.FromResult<GiftFrames<string>?>(Frames()));
        GiftTrack<string> previous = Assert.IsType<GiftTrack<string>>(cache.Acquire(Source(0), Changed));
        CancellationToken token = previous.Token;
        cache.Release(previous, Changed);
        Assert.True(token.IsCancellationRequested);
        Assert.False(await previous.Loaded);
        GiftTrack<string> current = Assert.IsType<GiftTrack<string>>(cache.Acquire(Source(0), Changed));
        GiftFrames<string> late = Frames();
        pending.SetResult(late);
        await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        Assert.Equal(0, late.Count);
        Assert.True(await current.Loaded);
        Assert.True(cache.Running);
        Assert.Same(current, cache.Acquire(Source(0), Changed));
    });

    [Fact]
    public void LimitsDecodeWorkAndAdvancesOnlyOnFrameChanges()
    {
        Assert.False(GiftFrames<string>.Accepts(0, 1, 1));
        Assert.False(GiftFrames<string>.Accepts(513, 64, 1));
        Assert.False(GiftFrames<string>.Accepts(32, 32, 121));
        Assert.False(GiftFrames<string>.Accepts(512, 512, 40));
        Assert.Equal(1, GiftFrames<string>.FrameLimit(512, 512, 40));
        Assert.Equal(0, GiftFrames<string>.FrameLimit(513, 513, 40));
        Assert.Equal(30, GiftFrames<string>.FrameLimit(140, 140, 30));
        using GiftTrack<string> track = new(Source(0));
        int paints = 0;
        track.Subscribe(() => paints++);
        track.Complete(Frames(), 10);
        track.Advance(88);
        Assert.Equal(0, paints);
        track.Advance(110);
        Assert.Equal("乙", track.Current);
        track.Advance(110 + 300 * 8);
        Assert.Equal(1, paints);
        track.Advance(10 + 300 * 9);
        Assert.Equal("甲", track.Current);
        Assert.Equal(2, paints);
    }

    private static GiftFrames<string> Frames()
    {
        GiftFrames<string> frames = new();
        frames.Add("甲", 100);
        frames.Add("乙", 200);
        return frames;
    }

    private static Uri Source(int index) => new($"https://i0.hdslb.com/test/gift-{index}.webp");

    private static void Changed() { }
}
