using System.Net.Http;

namespace DanmakuLite.ViewModels.Rankings;

// 与房间同寿命。工具面板重排、浮动和单栏切换共用结果，隐藏时不发请求。
internal sealed class RankListViewModel(RoomRankKind initialKind, TimeProvider? clock = null)
{
    private static readonly TimeSpan Freshness = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan RetryInterval = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan OpenDelay = TimeSpan.FromMilliseconds(150);
    private readonly RoomRankKind _initialKind = initialKind;
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;
    private readonly Dictionary<RoomRankKind, RankSnapshot> _snapshots = [];
    private readonly Dictionary<RoomRankKind, long> _attempts = [];
    private IRoomRankSource? _source;
    private long _roomId;
    private long _anchorId;
    private bool _visible;
    private bool _showNames = true;
    private CancellationTokenSource? _pending;
    private IReadOnlyList<RankEntry> _summary = [];
    private bool _received;
    private string? _error;

    internal event Action? Changed;
    internal RoomRankKind Kind { get; private set; } = initialKind;
    internal bool IsAudience => Kind == RoomRankKind.Audience;
    internal bool IsLoading => _pending != null;
    internal bool CanFetch => _showNames && _source != null && _roomId > 0 && _anchorId > 0;
    internal bool CanLoadMore => CanFetch && Current?.HasMore == true;
    internal IReadOnlyList<RankEntry>? Items => _showNames ? Current?.Items ?? _summary : null;
    internal long? Total => Current?.Total;
    internal string? Error => _error;
    internal string Hint => !_showNames ? "已关闭昵称显示" : IsLoading ? "正在加载…"
        : _error ?? (Current == null && IsAudience && !_received ? "等待高能榜推送"
            : IsAudience ? "暂无上榜用户" : "暂无大航海成员");
    private RankSnapshot? Current => _snapshots.GetValueOrDefault(Kind);

    internal void Attach(IRoomRankSource? source, long roomId, long anchorId)
    {
        Reset();
        _source = source;
        _roomId = roomId;
        _anchorId = anchorId;
        Kind = _initialKind;
        _ = OpenAsync();
    }

    internal void ShowNames(bool enabled)
    {
        if (_showNames == enabled)
        {
            return;
        }

        _showNames = enabled;
        if (!enabled)
        {
            Reset();
        }

        _ = OpenAsync();
    }

    internal void SetSummary(IReadOnlyList<RankEntry> entries, bool received)
    {
        if (!_showNames || ReferenceEquals(_summary, entries) && _received == received)
        {
            return;
        }

        _summary = entries;
        _received = received;
        // 实时推送只包含前几名，不能把已经展开的公开名单缩回摘要。
        if (Current == null)
        {
            Changed?.Invoke();
        }
    }

    internal Task SetVisibleAsync(bool visible)
    {
        if (_visible == visible)
        {
            return Task.CompletedTask;
        }

        _visible = visible;
        if (visible)
        {
            return OpenAsync();
        }

        Cancel();
        return Task.CompletedTask;
    }

    internal Task SelectAsync(RoomRankKind kind)
    {
        if (kind == Kind || IsAudience || kind == RoomRankKind.Audience || !Enum.IsDefined(kind))
        {
            return Task.CompletedTask;
        }

        Cancel();
        Kind = kind;
        _error = null;
        return OpenAsync();
    }

    private Task OpenAsync()
    {
        Changed?.Invoke();
        if (!_visible || !CanFetch || Current is { } snapshot && _clock.GetElapsedTime(snapshot.Timestamp) < Freshness)
        {
            return Task.CompletedTask;
        }

        return LoadAsync(first: true, automatic: true);
    }

    internal Task RefreshAsync() => LoadAsync(first: true, automatic: false);

    internal Task LoadMoreAsync() => LoadAsync(first: false, automatic: false);

    private async Task LoadAsync(bool first, bool automatic)
    {
        if (!_visible || !CanFetch || _source == null || IsLoading || !first && !CanLoadMore)
        {
            return;
        }

        RoomRankKind kind = Kind;
        TimeSpan delay = automatic ? OpenDelay : TimeSpan.Zero;
        if (first && _attempts.TryGetValue(kind, out long last) && _clock.GetElapsedTime(last) < RetryInterval)
        {
            if (!automatic)
            {
                return;
            }

            // 在上次请求完成前切走又切回，等待剩余的间隔，避免空名单卡在提示上。
            TimeSpan remaining = RetryInterval - _clock.GetElapsedTime(last);
            if (remaining > delay)
            {
                delay = remaining;
            }
        }

        using CancellationTokenSource request = new();
        _pending = request;
        _error = null;
        Changed?.Invoke();
        try
        {
            // 切页和拖动过程中会短暂创建面板。只在视图停稳后启动自动加载。
            if (delay > TimeSpan.Zero)
            {
                await Task.Delay(delay, request.Token);
            }

            request.Token.ThrowIfCancellationRequested();
            if (first)
            {
                _attempts[kind] = _clock.GetTimestamp();
            }

            RankSnapshot? previous = first ? null : Current;
            int page = (previous?.Page ?? 0) + 1;
            RoomRankPage result = await _source.GetRoomRankAsync(_roomId, _anchorId, kind, page, request.Token);
            if (_pending != request || request.IsCancellationRequested)
            {
                return;
            }

            RankSnapshot snapshot = previous ?? new RankSnapshot(_clock.GetTimestamp());
            snapshot.Append(result);
            _snapshots[kind] = snapshot;
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested)
        {
            // 旧房间、离开的标签或已关闭的浮窗不再接收结果。
        }
        catch (Exception error) when (error is BilibiliException or HttpRequestException or OperationCanceledException
            or TimeoutException or ObjectDisposedException)
        {
            if (_pending == request)
            {
                _error = Feedback.Describe(error);
            }
        }
        finally
        {
            if (_pending == request)
            {
                _pending = null;
                Changed?.Invoke();
            }
        }
    }

    private void Cancel()
    {
        CancellationTokenSource? previous = _pending;
        _pending = null;
        previous?.Cancel();
    }

    private void Reset()
    {
        Cancel();
        _summary = [];
        _received = false;
        _error = null;
        _snapshots.Clear();
        _attempts.Clear();
    }
}
