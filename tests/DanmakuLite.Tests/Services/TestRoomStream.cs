using DanmakuLite.Services.Rooms;
using DanmakuLite.Bilibili.Api;
using DanmakuLite.Bilibili.Messages;

namespace DanmakuLite.Tests.Services;

internal sealed class TestRoomStream(Room current) : IRoomStream
{
    internal Func<long, CancellationToken, Task<Room>>? Lookup { get; init; }
    public int RefreshCount { get; private set; }
    public int ListenCount { get; private set; }
    public int SnapshotCount { get; private set; }
    public Func<int, Action, Action<LiveMessage>, CancellationToken, Task> Listen { get; init; } =
        (_, _, _, _) => Task.CompletedTask;

    public Task<Room> GetRoomAsync(long roomId, CancellationToken token)
    {
        RefreshCount++;
        return Lookup?.Invoke(roomId, token) ?? Task.FromResult(current);
    }

    public Task ListenAsync(long roomId, Action connected, Action<LiveMessage> receive, CancellationToken token)
    {
        ListenCount++;
        return Listen(ListenCount, connected, receive, token);
    }

    public Task<IReadOnlyDictionary<LiveEventKind, string>> GetStatisticsAsync(
        long roomId,
        IReadOnlyCollection<LiveEventKind> missing,
        CancellationToken token)
    {
        SnapshotCount++;
        return Task.FromResult<IReadOnlyDictionary<LiveEventKind, string>>(missing.ToDictionary(kind => kind, _ => "0"));
    }
}
