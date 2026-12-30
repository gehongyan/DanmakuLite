namespace DanmakuLite.Services.Rooms;

internal interface IRoomStream
{
    IComposerApi? Composer => null;

    public Task<Room> GetRoomAsync(long roomId, CancellationToken token);

    public Task<ComposerProfile> GetComposerProfileAsync(long roomId, long userId, CancellationToken token) =>
        Task.FromResult(new ComposerProfile(null));

    public Task SendAsync(long roomId, string message, DanmakuStyle style, CancellationToken token);

    public Task SendAsync(long roomId, LiveEmoticon emoticon, DanmakuStyle style, CancellationToken token);

    public Task ListenAsync(long roomId, Action connected, Action<LiveMessage> receive, CancellationToken token);

    public Task<IReadOnlyDictionary<LiveEventKind, string>> GetStatisticsAsync(
        long roomId,
        IReadOnlyCollection<LiveEventKind> missing,
        CancellationToken token);
}
