using DanmakuLite.Models;
using DanmakuLite.Models.Settings;
using DanmakuLite.Services.Accounts;
using DanmakuLite.Services.Rooms;

namespace DanmakuLite.Shell;

// 选房与弹幕连接是两个独立的生命周期。在新房间确认之前继续显示原房间。
internal sealed class RoomCoordinator(
    IRoomHost window,
    AppSettings settings,
    IAccountState accounts,
    IRoomStream stream,
    PresenceMonitor presence,
    DanmakuLimitMonitor? limits = null)
{
    private ComposerSession? _composer;
    private CancellationTokenSource? _selection;
    private CancellationTokenSource? _connection;

    internal RoomSession? Session { get; private set; }
    internal bool Selecting => _selection != null;

    internal void CancelSelection()
    {
        CancellationTokenSource? previous = _selection;
        _selection = null;
        previous?.Cancel();
    }

    internal async Task SelectAsync(long id)
    {
        if (Selecting || window.ClosingDown || window.Page != Screen.Rooms)
        {
            return;
        }

        if (accounts.Restoring)
        {
            window.Rooms.Error("正在恢复登录状态，请稍候再试");
            return;
        }

        using CancellationTokenSource request = new();
        _selection = request;
        window.Rooms.SetBusy(true);
        Room room;
        try
        {
            room = await stream.GetRoomAsync(id, request.Token);
            if (_selection != request)
            {
                return;
            }
        }
        catch (Exception error)
        {
            if (_selection != request)
            {
                return;
            }

            FinishSelection();
            bool needsLogin = Feedback.NeedsLogin(error);
            if (needsLogin)
            {
                window.SessionExpired();
            }

            window.Rooms.Error(Feedback.Describe(error), needsLogin);
            return;
        }

        FinishSelection();
        if (window.Chat.Sending)
        {
            window.Rooms.Error("请等待本次发送结束后再切换");
            return;
        }

        Enter(room);
    }

    private void FinishSelection()
    {
        _selection = null;
        window.Rooms.SetBusy(false);
    }

    private void Enter(Room room)
    {
        MessageTimeline? history = Session is { } previous
            && previous.Room.RoomId == room.RoomId && previous.Room.UserId == room.UserId
            ? previous.Timeline : null;
        if (history == null)
        {
            window.Speech.Stop();
        }

        StopConnection();

        RoomSession session = new(stream, room, Task.Delay, history ?? new MessageTimeline(settings.HistoryLimit));
        HistoryLimits.Apply(session.Timeline, settings);
        Session = session;
        if (history == null)
        {
            window.Chat.Attach(room.RoomId, session.Timeline, room.UserId);
        }

        settings.Visit(room.RoomId);
        window.Navigate(Screen.Chat);
        _ = ConnectAsync(session);
        window.ScheduleSave();
    }

    internal async Task SendAsync(LiveEmoticon? emoticon)
    {
        if (window.ClosingDown || Session is not { } session || window.Chat.Sending)
        {
            return;
        }

        if (accounts.Current is not { } account)
        {
            window.OpenLogin();
            return;
        }

        string text = emoticon == null ? window.Chat.Draft.Trim() : "";
        if (emoticon == null && text.Length == 0)
        {
            window.Toast("请输入弹幕内容");
            window.Chat.Compose();
            return;
        }

        if (emoticon == null && limits?.Limit is { } limit && DanmakuLength.CountUnits(text) > limit)
        {
            window.Toast($"弹幕超过当前房间的 {limit} 单位上限，请缩短后再发");
            window.Chat.Compose();
            return;
        }

        if (_composer is { Saving: true })
        {
            window.Toast("正在保存灯牌或弹幕样式，请稍后再发");
            return;
        }

        DanmakuStyle style = _composer?.Styles.Current ?? DanmakuStyle.Default;
        window.Chat.BeginSend(emoticon != null);
        try
        {
            long roomId = session.Room.RoomId;
            if (emoticon == null)
            {
                await stream.SendAsync(roomId, text, style, window.Lifetime);
            }
            else
            {
                await stream.SendAsync(roomId, emoticon, style, window.Lifetime);
            }
        }
        catch (Exception error)
        {
            if (window.ClosingDown || Session != session)
            {
                return;
            }

            window.Chat.EndSend(success: false);
            // 同一账号也可能已重新登录。旧凭据的失败不能注销新的登录。
            if (ReferenceEquals(account, accounts.Current))
            {
                ShowSendError(error);
            }

            return;
        }

        if (window.ClosingDown || Session != session)
        {
            return;
        }

        window.Chat.EndSend(success: true);
        if (ReferenceEquals(account, accounts.Current))
        {
            window.ConfirmSend(emoticon != null);
        }
    }

    private void ShowSendError(Exception error)
    {
        if (Feedback.NeedsLogin(error))
        {
            window.SessionExpired();
            if (window.IsVisible && window.Page == Screen.Chat)
            {
                window.OpenLogin();
            }

            window.Toast("登录已失效，草稿已保留");
            return;
        }

        // 网络异常时服务端可能已经收到消息，避免自动重发造成重复弹幕。
        window.Toast(error is BilibiliException ? Feedback.Describe(error) : "发送结果未确认，请检查直播间后再试");
    }

    internal void Forget()
    {
        window.Speech.Stop();
        StopConnection();
        Session = null;
        UpdatePresence();
        window.Chat.Attach(0, new MessageTimeline());
        window.UpdateHeader(null);
    }

    internal void Reconnect()
    {
        if (Session is not { } session || window.ClosingDown)
        {
            return;
        }

        if (accounts.Current == null)
        {
            window.OpenLogin();
            return;
        }

        StopConnection();
        _ = ConnectAsync(session);
    }

    internal void StopConnection()
    {
        presence.Stop();
        limits?.Attach(0, 0);
        window.Chat.BindComposer(null);
        _composer?.Dispose();
        _composer = null;
        CancellationTokenSource? previous = _connection;
        _connection = null;
        previous?.Cancel();
        Session?.Timeline.ClearStatistics();
    }

    private async Task ConnectAsync(RoomSession session)
    {
        using CancellationTokenSource connection = new();
        _connection = connection;
        long userId = accounts.Current?.UserId ?? 0;
        if (stream.Composer is { } api && userId > 0 && session.Room.UserId > 0)
        {
            ComposerTarget target = new(session.Room.RoomId, session.Room.UserId, userId);
            _composer = new ComposerSession(api, target, window.Toast, window.SessionExpired);
            _composer.Likes.SetLive(session.Room.IsLive);
            window.Chat.BindComposer(_composer);
        }

        limits?.Attach(session.Room.RoomId, userId, _composer);
        CancellationToken token = connection.Token;
        try
        {
            await session.RunAsync(status =>
            {
                if (token.IsCancellationRequested || window.ClosingDown)
                {
                    return;
                }

                ShowStatus(session, status);
            }, token, room =>
            {
                if (!token.IsCancellationRequested && !window.ClosingDown)
                {
                    window.UpdateHeader(room);
                }
            });
        }
        catch (Exception error)
        {
            if (_connection != connection || window.ClosingDown)
            {
                return;
            }

            if (Feedback.NeedsLogin(error) && accounts.Current != null)
            {
                window.SessionExpired();
            }
            else
            {
                ShowDisconnected(Feedback.Describe(error), retry: true);
            }
        }
        finally
        {
            if (_connection == connection)
            {
                _connection = null;
                UpdatePresence();
            }
        }
    }

    private void ShowStatus(RoomSession session, RoomConnectionStatus status)
    {
        string label = status.State switch
        {
            RoomConnectionState.Offline => "未开播",
            RoomConnectionState.Connecting => "连接中",
            RoomConnectionState.Connected => "直播中",
            RoomConnectionState.Disconnected => "已断开",
            _ => throw new ArgumentOutOfRangeException(nameof(status))
        };
        string? detail = status.RetrySeconds > 0 ? $"连接中断，{status.RetrySeconds} 秒后重连" : null;
        RenderConnection(session, label, detail, retry: false,
            connecting: status.State == RoomConnectionState.Connecting);
    }

    internal void ShowDisconnected(string reason, bool retry = false)
    {
        if (Session is { } session)
        {
            RenderConnection(session, "未连接", reason, retry);
        }
    }

    private void RenderConnection(
        RoomSession session,
        string label,
        string? detail,
        bool retry,
        bool connecting = false)
    {
        Room room = session.Room;
        _composer?.Likes.SetLive(room.IsLive);
        window.UpdateHeader(room);
        window.ShowConnection(label, session.IsConnected && _connection != null);
        UpdatePresence();
        limits?.UpdateConnection(waitingForPresence: connecting && settings.MaintainPresence);
        window.Chat.Status(room.IsLive, accounts.Current != null, detail, retry);
        if (!room.IsLive && window.Speech.Listening)
        {
            window.Speech.Stop();
        }

        window.UpdateSpeech();
    }

    internal void UpdatePresence()
    {
        long roomId = _connection != null && Session is { IsConnected: true, Room.IsLive: true } active
            ? active.Room.RoomId : 0;
        presence.Update(settings.MaintainPresence
            && !window.ClosingDown, accounts.Current?.UserId ?? 0, roomId, Session);
    }
}
