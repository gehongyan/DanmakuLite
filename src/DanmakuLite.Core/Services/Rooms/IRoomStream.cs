namespace DanmakuLite.Services.Rooms;

internal interface IRoomStream
{
    public Task<Room> GetRoomAsync(long roomId, CancellationToken token);

    public Task<int?> GetDanmakuLimitAsync(long roomId, long userId, CancellationToken token) =>
        Task.FromResult<int?>(null);

    public Task SendAsync(long roomId, string message, CancellationToken token);

    public Task SendAsync(long roomId, LiveEmoticon emoticon, CancellationToken token);

    public Task ListenAsync(long roomId, Action connected, Action<LiveMessage> receive, CancellationToken token);

    public Task<IReadOnlyDictionary<LiveEventKind, string>> GetStatisticsAsync(
        long roomId,
        IReadOnlyCollection<LiveEventKind> missing,
        CancellationToken token);
}
