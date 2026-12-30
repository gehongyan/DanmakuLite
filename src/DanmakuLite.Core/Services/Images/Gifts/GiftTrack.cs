namespace DanmakuLite.Services.Images;

// 同一礼物在消息、分栏和置顶区共享一条时间线，最后一个订阅者离开时暂停。
internal sealed class GiftTrack<T>(Uri uri) : IDisposable where T : class
{
    private readonly CancellationTokenSource _lifetime = new();
    private readonly TaskCompletionSource<bool> _loaded = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private GiftFrames<T>? _frames;
    private long _start;
    private event Action? Changed;

    internal Uri Uri { get; } = uri;
    internal T? Current { get; private set; }
    internal CancellationToken Token => _lifetime.Token;
    internal Task<bool> Loaded => _loaded.Task;
    internal bool Active => Changed != null;
    internal bool Playing => Active && _frames?.Count > 1;
    internal bool EvictWhenIdle { get; set; }

    internal void Subscribe(Action changed) => Changed += changed;
    internal void Unsubscribe(Action changed) => Changed -= changed;

    internal void Complete(GiftFrames<T>? frames, long start)
    {
        if (frames is { Count: 0 })
        {
            frames.Dispose();
            frames = null;
        }
        _frames = frames;
        _start = start;
        Current = frames?.At(0);
        _loaded.TrySetResult(frames != null);
    }

    internal void Advance(long now)
    {
        if (!Playing || _frames == null)
        {
            return;
        }

        T frame = _frames.At(now - _start);
        if (frame != Current)
        {
            Current = frame;
            Changed?.Invoke();
        }
    }

    public void Dispose()
    {
        Changed = null;
        _lifetime.Cancel();
        _lifetime.Dispose();
        _loaded.TrySetResult(false);
        _frames?.Dispose();
        _frames = null;
        Current = null;
    }
}
