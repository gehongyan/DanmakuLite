namespace DanmakuLite.Services.Rooms;

internal interface IRoomStream
{
    Task<Room> GetRoomAsync(long roomId, CancellationToken token);

    Task SendAsync(long roomId, string message, CancellationToken token);

    Task SendAsync(long roomId, LiveEmoticon emoticon, CancellationToken token);

    Task ListenAsync(long roomId, Action connected, Action<LiveMessage> receive, CancellationToken token);

    Task<IReadOnlyDictionary<LiveEventKind, string>> GetStatisticsAsync(
        long roomId,
        IReadOnlyCollection<LiveEventKind> missing,
        CancellationToken token);
}
