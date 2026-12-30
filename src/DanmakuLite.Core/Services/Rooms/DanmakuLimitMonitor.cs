using System.IO;
using System.Net.Http;

namespace DanmakuLite.Services.Rooms;

// 由窗口线程管理。进入房间时优先复用账号进房结果，其余情况单独预取一次。
internal sealed class DanmakuLimitMonitor(
    Func<long, long, CancellationToken, Task<int?>> load,
    Action<int?> display,
    TimeProvider? clock = null)
{
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;
    private CancellationTokenSource? _request;
    private CancellationToken? _presence;
    private long? _attempt;
    private long _roomId;
    private long _userId;
    private bool _waitingForPresence;
    private bool _deferred;

    internal int? Limit { get; private set; }

    internal void Attach(long roomId, long userId)
    {
        CancelRequest();
        _roomId = roomId;
        _userId = userId;
        _attempt = null;
        _presence = null;
        _waitingForPresence = false;
        _deferred = false;
        SetLimit(null);
    }

    internal void UpdateConnection(bool waitingForPresence)
    {
        _waitingForPresence = waitingForPresence;
        // 未开播也能发言。只在首次进入或连接中有待处理的编辑时查询，离线刷新不轮询。
        if (!waitingForPresence && (_attempt == null || _deferred))
        {
            Request();
        }
    }

    internal IProgress<int?> ObservePresence(CancellationToken token)
    {
        CancelRequest();
        _deferred = false;
        _presence = token;
        _attempt = _clock.GetTimestamp();
        return new Progress<int?>(value =>
        {
            if (!token.IsCancellationRequested && _presence == token)
            {
                SetLimit(value);
            }
        });
    }

    internal void Request()
    {
        if (_roomId <= 0 || _userId <= 0 || _request != null)
        {
            return;
        }

        _deferred = _waitingForPresence;
        if (_deferred)
        {
            return;
        }

        // 同一草稿持续输入不发请求。下次编辑可重新获取已变化的权益，失败后也要退避。
        TimeSpan cooldown = Limit.HasValue ? TimeSpan.FromMinutes(5) : TimeSpan.FromMinutes(1);
        if (_attempt is { } last && _clock.GetElapsedTime(last) < cooldown)
        {
            return;
        }

        _attempt = _clock.GetTimestamp();
        _ = LoadAsync();
    }

    private async Task LoadAsync()
    {
        using CancellationTokenSource request = _request = new();
        int? limit = null;
        try
        {
            limit = await load(_roomId, _userId, request.Token);
        }
        catch (Exception error) when (error is BilibiliException or HttpRequestException
            or IOException or OperationCanceledException or TimeoutException)
        {
            // 辅助查询失败时仍可正常发送，由平台判断。不能据此注销账号或丢弃草稿。
        }
        finally
        {
            if (_request == request)
            {
                _request = null;
                SetLimit(limit);
            }
        }
    }

    private void SetLimit(int? value)
    {
        if (Limit != value)
        {
            Limit = value;
            display(value);
        }
    }

    private void CancelRequest()
    {
        CancellationTokenSource? previous = _request;
        _request = null;
        previous?.Cancel();
    }
}
