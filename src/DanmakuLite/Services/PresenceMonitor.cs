namespace DanmakuLite.Services;

/// <summary>由窗口线程管理。每次登录和直播连接至多启动一次进房上报。</summary>
internal sealed class PresenceMonitor(
    Func<long, long, IProgress<string>, CancellationToken, Task> maintain,
    Action<string> show)
{
    private CancellationTokenSource? _active;
    private (long Room, long User)? _target;

    public void Update(bool enabled, long userId, long connectedRoomId)
    {
        if (!enabled || userId <= 0 || connectedRoomId <= 0)
        {
            Stop();
            if (enabled) show(userId <= 0 ? "登录后可用" : "等待连接正在直播的房间");
            return;
        }
        if (_target == (connectedRoomId, userId)) return;
        Stop();
        _target = (connectedRoomId, userId);
        _active = new CancellationTokenSource();
        _ = RunAsync(connectedRoomId, userId, _active);
    }

    public void Stop()
    {
        _target = null;
        var previous = _active;
        _active = null;
        previous?.Cancel();
    }

    private async Task RunAsync(long roomId, long userId, CancellationTokenSource active)
    {
        try
        {
            show($"正在以当前账号进入 {roomId}…");
            var progress = new Progress<string>(message =>
            {
                if (_active == active) show(message);
            });
            await maintain(roomId, userId, progress, active.Token);
        }
        catch (OperationCanceledException) when (active.IsCancellationRequested) { }
        catch (Exception ex)
        {
            // 上报失败不能打断正常收发。保留目标，避免拖动设置滑块触发重复进房。
            if (_active == active) show($"在线上报已停止 · {Feedback.Describe(ex)}");
        }
        finally
        {
            if (_active == active) _active = null;
            active.Dispose();
        }
    }
}
