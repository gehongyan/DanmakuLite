using DanmakuLite.Bilibili.Api;

namespace DanmakuLite.Tests.Views;

internal sealed class ScriptedRoomDirectory : IRoomDirectory
{
    private readonly Queue<Task<RoomPage>> _pages = new();
    internal List<int> FollowingPages { get; } = [];
    internal List<(string Keyword, int Page)> Searches { get; } = [];
    internal CancellationToken LastRequest { get; private set; }

    internal void QueuePage(bool more, params long[] ids) =>
        _pages.Enqueue(Task.FromResult(Page(more, ids)));

    internal void QueueFollowingPage(bool more, int? liveCount, long[] live, params long[] offline)
    {
        IEnumerable<Room> rooms = live.Select(LiveRoom).Concat(offline.Select(id =>
            new Room(id, id, $"主播{id}", "", false, null)));
        _pages.Enqueue(Task.FromResult(new RoomPage(rooms.ToArray(), more, liveCount)));
    }

    // 即使调用方已经取消，也允许返回迟到的结果。
    internal TaskCompletionSource<RoomPage> QueuePending()
    {
        TaskCompletionSource<RoomPage> pending = new(TaskCreationOptions.RunContinuationsAsynchronously);
        _pages.Enqueue(pending.Task);
        return pending;
    }

    private static Room LiveRoom(long id) => new(id, id, $"主播{id}", "晚间聊天", true, null);

    internal static RoomPage Page(bool more, params long[] ids) => new(ids.Select(LiveRoom).ToArray(), more);

    public Task<RoomPage> GetFollowingPageAsync(int page, CancellationToken ct)
    {
        FollowingPages.Add(page);
        LastRequest = ct;
        return _pages.Dequeue();
    }

    public Task<RoomPage> SearchRoomsAsync(string keyword, int page, CancellationToken ct)
    {
        Searches.Add((keyword, page));
        LastRequest = ct;
        return _pages.Dequeue();
    }
}
