using DanmakuLite.Bilibili.Protocol;

namespace DanmakuLite.Services.Rooms;

internal sealed class BilibiliRoomStream(BilibiliClient client) : IRoomStream
{
    private readonly DanmakuSocket _socket = new();

    public Task<Room> GetRoomAsync(long roomId, CancellationToken token) => client.GetRoomAsync(roomId, token);

    public Task<int?> GetDanmakuLimitAsync(long roomId, long userId, CancellationToken token) =>
        client.GetDanmakuLimitAsync(roomId, userId, token);

    public Task SendAsync(long roomId, string message, CancellationToken token) =>
        client.SendAsync(roomId, message, token);

    public Task SendAsync(long roomId, LiveEmoticon emoticon, CancellationToken token) =>
        client.SendEmoticonAsync(roomId, emoticon, token);

    public async Task ListenAsync(long roomId, Action connected, Action<LiveMessage> receive, CancellationToken token)
    {
        // 每次重连都要重新取票。取票与收包均无需占用窗口线程。
        DanmakuConnection connection = await client.GetDanmakuConnectionAsync(roomId, token).ConfigureAwait(false);
        await _socket.RunAsync(connection, connected, receive, token).ConfigureAwait(false);
    }

    public Task<IReadOnlyDictionary<LiveEventKind, string>> GetStatisticsAsync(
        long roomId,
        IReadOnlyCollection<LiveEventKind> missing,
        CancellationToken token) =>
        client.GetRoomStatisticsAsync(roomId, missing, token);
}
