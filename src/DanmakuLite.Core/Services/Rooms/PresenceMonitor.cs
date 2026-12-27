using DanmakuLite.Models.Settings;

namespace DanmakuLite.Services.Rooms;

/// <summary>由窗口线程管理。每次登录和直播连接至多启动一次进房上报。</summary>
internal sealed class PresenceMonitor(
    Func<long, long, IProgress<string>, CancellationToken, Task> maintain,
    Action<string> show, Action<string>? showEntrance = null)
{
    private CancellationTokenSource? _active;
    private (long Room, long User)? _target;
    private Action? _detach;

    public void Update(bool enabled, long userId, long connectedRoomId, RoomSession? session = null)
    {
        if (!enabled || userId <= 0 || connectedRoomId <= 0)
        {
            Stop();
            if (enabled)
            {
                show(userId <= 0 ? "登录后可用" : "等待连接正在直播的房间");
            }

            return;
        }
        if (_target == (connectedRoomId, userId))
        {
            return;
        }

        Stop();
        _target = (connectedRoomId, userId);
        CancellationTokenSource active = _active = new CancellationTokenSource();
        CancellationToken token = active.Token;
        if (session != null && session.Room.RoomId == connectedRoomId && showEntrance != null)
        {
            // 在初始化账号前订阅。只将本人进场的类型和本机接收时间送到窗口线程。
            IProgress<string> result = new Progress<string>(text =>
            {
                if (_active?.Token == token)
                {
                    showEntrance(text);
                }
            });
            void Observe(LiveMessage message)
            {
                if (message.UserId != userId || message.IsAnonymous || message.Event is not { } kind)
                {
                    return;
                }

                result.Report($"{DateTime.Now:HH:mm:ss} 本机收到本人的{LiveEventOptions.Label(kind)}推送");
            }
            session.EntranceReceived += Observe;
            _detach = () => session.EntranceReceived -= Observe;
        }
        _ = RunAsync(connectedRoomId, userId, active);
    }

    public void Stop()
    {
        _target = null;
        _detach?.Invoke();
        _detach = null;
        showEntrance?.Invoke("");
        CancellationTokenSource? previous = _active;
        _active = null;
        previous?.Cancel();
    }

    private async Task RunAsync(long roomId, long userId, CancellationTokenSource active)
    {
        try
        {
            show($"正在以当前账号进入 {roomId}…");
            CancellationToken token = active.Token;
            Progress<string> progress = new(message =>
            {
                if (_active?.Token == token)
                {
                    show(message);
                }
            });
            await maintain(roomId, userId, progress, token);
        }
        catch (OperationCanceledException) when (active.IsCancellationRequested) { }
        catch (Exception ex)
        {
            // 上报失败不能打断正常收发。保留目标，避免拖动设置滑块触发重复进房。
            if (_active == active)
            {
                show($"在线上报已停止 · {Feedback.Describe(ex)}");
            }
        }
        finally
        {
            if (_active == active)
            {
                _active = null;
                _detach?.Invoke();
                _detach = null;
            }
            active.Dispose();
        }
    }
}
