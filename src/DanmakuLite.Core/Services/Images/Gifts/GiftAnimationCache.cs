namespace DanmakuLite.Services.Images;

// 由客户端在 UI 线程持有。16 份最坏情况下的 40 × 40 × 120 帧约为 12 MiB。
// 达到上限时只淘汰离屏项，全部在用时新增礼物退回静态图。
internal sealed class GiftAnimationCache<T>(
    Func<Uri, CancellationToken, Task<GiftFrames<T>?>> load) : IDisposable where T : class
{
    private const int Limit = 16;
    private readonly Dictionary<Uri, LinkedListNode<GiftTrack<T>>> _index = [];
    private readonly LinkedList<GiftTrack<T>> _recency = [];
    private readonly GiftTrack<T>?[] _snapshot = new GiftTrack<T>?[Limit];
    private PeriodicTimer? _timer;
    private bool _disposed;

    internal bool Running => _timer != null;

    internal GiftTrack<T>? Acquire(Uri uri, Action changed)
    {
        if (_disposed)
        {
            return null;
        }

        if (_index.TryGetValue(uri, out LinkedListNode<GiftTrack<T>>? node))
        {
            _recency.Remove(node);
            _recency.AddFirst(node);
            node.Value.Subscribe(changed);
            Start(node.Value);
            return node.Value;
        }

        if (_index.Count >= Limit)
        {
            GiftTrack<T>? idle = _recency.LastOrDefault(item => !item.Active);
            if (idle == null)
            {
                return null;
            }
            Remove(idle);
        }

        GiftTrack<T> track = new(uri);
        _index.Add(uri, _recency.AddFirst(track));
        track.Subscribe(changed);
        _ = StartAsync(track);
        return track;
    }

    private async Task StartAsync(GiftTrack<T> track)
    {
        CancellationToken token = track.Token;
        GiftFrames<T>? frames = null;
        try
        {
            frames = await load(track.Uri, token);
        }
        catch (Exception error) when (error is OperationCanceledException or IOException or HttpRequestException
            or NotSupportedException or InvalidOperationException or FormatException or ArgumentException
            or DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
        {
            // 原生编解码器不可用时由控件使用静态图。
        }

        if (token.IsCancellationRequested)
        {
            frames?.Dispose();
            return;
        }

        track.Complete(frames, Environment.TickCount64);
        Start(track);
    }

    private void Start(GiftTrack<T> track)
    {
        if (_timer == null && track.Playing)
        {
            _timer = new PeriodicTimer(TimeSpan.FromMilliseconds(34));
            _ = AnimateAsync(_timer);
        }
    }

    private async Task AnimateAsync(PeriodicTimer timer)
    {
        while (await timer.WaitForNextTickAsync() && _timer == timer)
        {
            long now = Environment.TickCount64;
            // 重绘回调可能释放当前行，遍历快照以免修改正在枚举的集合。
            int count = _recency.Count;
            _recency.CopyTo(_snapshot!, 0);
            for (int i = 0; i < count; i++)
            {
                _snapshot[i]?.Advance(now);
                _snapshot[i] = null;
            }
        }
    }

    internal void Release(GiftTrack<T> track, Action changed)
    {
        track.Unsubscribe(changed);
        if (_disposed || track.Active)
        {
            return;
        }

        if (track.Current == null || track.EvictWhenIdle)
        {
            Remove(track);
        }
        if (_timer != null && !_recency.Any(entry => entry.Playing))
        {
            _timer.Dispose();
            _timer = null;
        }
    }

    private void Remove(GiftTrack<T> track)
    {
        if (_index.TryGetValue(track.Uri, out LinkedListNode<GiftTrack<T>>? node) && node.Value == track)
        {
            _index.Remove(track.Uri);
            _recency.Remove(node);
            track.Dispose();
        }
    }

    internal void Clear()
    {
        foreach (GiftTrack<T> track in _recency.ToArray())
        {
            if (track.Active)
            {
                track.EvictWhenIdle = true;
            }
            else
            {
                Remove(track);
            }
        }
    }

    public void Dispose()
    {
        _disposed = true;
        _timer?.Dispose();
        _timer = null;
        foreach (GiftTrack<T> track in _recency)
        {
            track.Dispose();
        }
        _index.Clear();
        _recency.Clear();
    }
}
