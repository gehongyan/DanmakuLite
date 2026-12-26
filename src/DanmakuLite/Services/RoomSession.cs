using System.IO;
using System.Net.Http;
using System.Net.WebSockets;
using DanmakuLite.Bilibili.Protocol;

namespace DanmakuLite.Services;

internal sealed class RoomSession(BilibiliClient client, Room room, MessageTimeline? timeline = null)
{
    public Room Room { get; private set; } = room;
    public MessageTimeline Timeline { get; } = timeline ?? new();
    private CancellationToken? _joined;
    public bool IsConnected => _joined is { IsCancellationRequested: false };

    public async Task RunAsync(Action<string, string?, bool> notify, CancellationToken token)
    {
        var socket = new DanmakuSocket();
        var backoff = 3;
        bool checkRoom = false;
        while (!token.IsCancellationRequested)
        {
            bool ended = false;
            try
            {
                if (checkRoom)
                {
                    var refreshed = await client.GetRoomAsync(Room.RoomId, token);
                    token.ThrowIfCancellationRequested();
                    if (refreshed.IsLive != Room.IsLive)
                        Timeline.Accept(new LiveMessage(MessageKind.Interaction, "", refreshed.IsLive ? "主播已开播" : "直播已结束",
                            DateTimeOffset.Now) { Event = refreshed.IsLive ? LiveEventKind.LiveStart : LiveEventKind.LiveEnd });
                    Room = refreshed;
                }
                checkRoom = true;
                if (!Room.IsLive)
                {
                    notify("未开播", null, false);
                    await Task.Delay(TimeSpan.FromMinutes(1), token);
                    continue;
                }

                notify("连接中", null, false);
                var connection = await client.GetDanmakuConnectionAsync(Room.RoomId, token);
                Task? listening = null;
                IProgress<bool> progress = new Progress<bool>(_ =>
                {
                    if (token.IsCancellationRequested || listening?.IsCompleted != false) return;
                    _joined = token;
                    notify("直播中", null, false);
                });
                listening = socket.RunAsync(connection, () =>
                {
                    backoff = 3;
                    progress.Report(true);
                }, Timeline.Accept, token);
                await listening;
                token.ThrowIfCancellationRequested();
                // 正常返回意味着已收到下播或切断事件，下一次查询确认是否重新开播。
                Room = Room with { IsLive = false };
                ended = true;
            }
            catch (Exception e) when (!token.IsCancellationRequested &&
                    e is WebSocketException or HttpRequestException or TimeoutException or OperationCanceledException or IOException)
            {
                // Only transport failures are retried. A fresh ticket is obtained on each attempt.
            }
            finally
            {
                // 重新登录或手动重连会复用时间线。旧连接的结束回调不能清空新连接的状态。
                if (_joined == token) _joined = null;
                if (!token.IsCancellationRequested) Timeline.ClearStatistics();
            }
            token.ThrowIfCancellationRequested();
            if (ended) notify("未开播", null, false);
            else notify("已断开", $"连接中断，{backoff} 秒后重连", false);
            await Task.Delay(TimeSpan.FromSeconds(backoff), token);
            backoff = Math.Min(90, backoff * 2);
        }
    }
}
