using DanmakuLite.Bilibili.Protocol;

namespace DanmakuLite.Services.Rooms;

internal sealed class BilibiliRoomStream(BilibiliClient client) : IRoomStream
{
    private readonly DanmakuSocket _socket = new();

    public IComposerApi Composer => client.Composer;

    public Task<Room> GetRoomAsync(long roomId, CancellationToken token) => client.GetRoomAsync(roomId, token);

    public Task<ComposerProfile> GetComposerProfileAsync(long roomId, long userId, CancellationToken token) =>
        client.GetComposerProfileAsync(roomId, userId, token);

    public Task SendAsync(long roomId, string message, DanmakuStyle style, CancellationToken token) =>
        client.SendAsync(roomId, message, style, token);

    public Task SendAsync(long roomId, LiveEmoticon emoticon, DanmakuStyle style, CancellationToken token) =>
        client.SendEmoticonAsync(roomId, emoticon, style, token);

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
