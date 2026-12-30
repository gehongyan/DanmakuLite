using DanmakuLite.Bilibili.Api;
using DanmakuLite.Bilibili.Messages;
using DanmakuLite.Services.Rooms;

namespace DanmakuLite.Tests.Services;

internal sealed class TestRoomStream(Room current) : IRoomStream
{
    public IComposerApi? Composer { get; init; }
    internal ComposerProfile? Profile { get; init; }
    internal DanmakuStyle? LastStyle { get; private set; }
    internal Func<long, CancellationToken, Task<Room>>? Lookup { get; init; }
    internal Func<long, long, CancellationToken, Task<int?>>? LoadLimit { get; init; }
    internal Func<long, string, LiveEmoticon?, CancellationToken, Task> Send { get; init; } =
        (_, _, _, _) => throw new InvalidOperationException("此测试不应发送弹幕。");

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

    public async Task<ComposerProfile> GetComposerProfileAsync(long roomId, long userId, CancellationToken token) =>
        Profile ?? new ComposerProfile(LoadLimit == null ? null : await LoadLimit(roomId, userId, token));

    public Task SendAsync(long roomId, string message, DanmakuStyle style, CancellationToken token)
    {
        LastStyle = style;
        return Send(roomId, message, null, token);
    }

    public Task SendAsync(long roomId, LiveEmoticon emoticon, DanmakuStyle style, CancellationToken token)
    {
        LastStyle = style;
        return Send(roomId, "", emoticon, token);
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
        return Task.FromResult<IReadOnlyDictionary<LiveEventKind, string>>(missing.ToDictionary(kind =>
            kind, _ => "0"));
    }
}
