using System.IO;
using System.Net.Http;
using System.Net.WebSockets;
using DanmakuLite.Bilibili.Protocol;

namespace DanmakuLite.Services;

internal sealed class RoomSession(BilibiliClient client, Room room, MessageTimeline? timeline = null)
{
    public Room Room { get; private set; } = room;
    public MessageTimeline Timeline { get; } = timeline ?? new();

    public async Task RunAsync(Action<string, string?, bool> notify, CancellationToken token)
    {
        var socket = new DanmakuSocket();
        var backoff = 3;
        bool checkRoom = false;
        while (!token.IsCancellationRequested)
        {
            try
            {
                if (checkRoom)
                {
                    var refreshed = await client.GetRoomAsync(Room.RoomId, token);
                    token.ThrowIfCancellationRequested();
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
                IProgress<bool> progress = new Progress<bool>(_ =>
                {
                    if (!token.IsCancellationRequested) notify("直播中", null, false);
                });
                await socket.RunAsync(connection, () =>
                {
                    backoff = 3;
                    progress.Report(true);
                }, Timeline.Accept, token);
            }
            catch (Exception e) when (!token.IsCancellationRequested &&
                    e is WebSocketException or HttpRequestException or TimeoutException or OperationCanceledException or IOException)
            {
                // Only transport failures are retried. A fresh ticket is obtained on each attempt.
            }
            token.ThrowIfCancellationRequested();
            notify("已断开", $"连接中断，{backoff} 秒后重连", false);
            await Task.Delay(TimeSpan.FromSeconds(backoff), token);
            backoff = Math.Min(90, backoff * 2);
        }
    }
}
