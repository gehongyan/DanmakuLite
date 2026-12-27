using System.Net.Http;
using DanmakuLite.Bilibili.Api;
using DanmakuLite.Bilibili.Messages;
using DanmakuLite.Tests.Services;
using DanmakuLite.ViewModels.Rankings;

namespace DanmakuLite.Tests.ViewModels;

public sealed class RankListViewModelTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    [Fact]
    public async Task VisibleListUsesOneSnapshotForAllCountersAndRepeatedOpens()
    {
        ManualClock clock = new();
        RankListViewModel list = new(RoomRankKind.Audience, clock);
        RankEntry[] rows = Enumerable.Range(1, 62).Select(rank => new RankEntry(rank, $"模拟观众{rank}")
        {
            Score = rank <= 7 ? 8 - rank : 0
        }).ToArray();
        TestRoomRankSource source = new()
        {
            Reply = (_, _, _) => Task.FromResult(new RoomRankPage(rows, 91, false))
        };
        list.Attach(source, 101, 202);
        list.SetSummary(rows[..7], true);
        Assert.Empty(source.Requests);
        Assert.Equal(7, list.Items?.Count);

        await list.SetVisibleAsync(true);
        Assert.Equal((101L, 202L, RoomRankKind.Audience, 1), Assert.Single(source.Requests));
        Assert.Equal(91, list.Total);
        Assert.Equal(62, list.Items?.Count);
        Assert.False(list.CanLoadMore);
        IReadOnlyList<RankEntry>? snapshot = list.Items;
        for (int i = 0; i < 60; i++)
        {
            list.SetSummary(rows[..7], true);
            await list.SetVisibleAsync(false);
            await list.SetVisibleAsync(true);
            await list.LoadMoreAsync();
        }

        Assert.Same(snapshot, list.Items);
        Assert.Single(source.Requests);
        clock.Advance(59_000);
        await list.SetVisibleAsync(false);
        await list.SetVisibleAsync(true);
        Assert.Single(source.Requests);
        clock.Advance(1_000);
        await list.SetVisibleAsync(false);
        await list.SetVisibleAsync(true);
        Assert.Equal(2, source.Requests.Count);
        Assert.NotSame(snapshot, list.Items);
    }

    [Fact]
    public async Task RapidlyClosingAndHidingNicknamesSuppressesRequests()
    {
        RankListViewModel list = new(RoomRankKind.Audience);
        TestRoomRankSource source = new();
        list.Attach(source, 101, 202);
        for (int i = 0; i < 40; i++)
        {
            Task opening = list.SetVisibleAsync(true);
            await list.SetVisibleAsync(false);
            await opening;
        }

        list.ShowNames(false);
        await list.SetVisibleAsync(true);
        list.SetSummary([new RankEntry(1, "不应显示")], true);
        await list.RefreshAsync();
        Assert.Empty(source.Requests);
        Assert.Null(list.Items);
        Assert.False(list.IsLoading);
        Assert.Equal("已关闭昵称显示", list.Hint);
    }

    [Fact]
    public async Task PagingKeepsTheOriginalCollectionAndStopsAfterNonAdvancingPages()
    {
        RankListViewModel list = new(RoomRankKind.GuardWeekly);
        RankEntry[] first = Enumerable.Range(1, 23)
            .Select(i => new RankEntry(i, $"模拟成员{i}") { UserId = i }).ToArray();
        TestRoomRankSource source = new()
        {
            Reply = (_, page, _) => Task.FromResult(new RoomRankPage(page == 1 ? first :
            [
                new RankEntry(24, "重复用户") { UserId = 2 },
                new RankEntry(25, "神秘人"), new RankEntry(26, "神秘人")
            ], 71, true))
        };
        list.Attach(source, 101, 202);
        await list.SetVisibleAsync(true);
        Assert.True(list.CanLoadMore);
        var rows = list.Items;
        Assert.Equal(23, rows?.Count);
        await list.LoadMoreAsync();
        Assert.Same(rows, list.Items);
        Assert.Equal(25, list.Items?.Count);
        Assert.True(list.CanLoadMore);
        await list.LoadMoreAsync();
        Assert.False(list.CanLoadMore);
        await list.LoadMoreAsync();
        Assert.Equal([1, 2, 3], source.Requests.Select(r => r.Page));

        await list.SelectAsync(RoomRankKind.GuardMonthly);
        await list.SelectAsync(RoomRankKind.GuardAccompany);
        await list.SelectAsync(RoomRankKind.GuardWeekly);
        Assert.Equal(5, source.Requests.Count);
        Assert.Same(rows, list.Items);
        Assert.Equal(25, list.Items?.Count);
    }

    [Fact]
    public async Task ConcurrentRequestsAreCoalescedAndChangingRoomsIgnoresAnUncooperativeTransport()
    {
        RankListViewModel list = new(RoomRankKind.GuardWeekly);
        TaskCompletionSource<CancellationToken> started = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource<RoomRankPage> reply = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestRoomRankSource source = new()
        {
            Reply = (_, _, token) =>
            {
                started.TrySetResult(token);
                return reply.Task;
            }
        };
        list.Attach(source, 101, 202);
        Task old = list.SetVisibleAsync(true);
        CancellationToken pending = await started.Task.WaitAsync(Timeout);
        await list.RefreshAsync();
        await list.LoadMoreAsync();
        Assert.Single(source.Requests);
        await list.SetVisibleAsync(false);
        Assert.True(pending.IsCancellationRequested);

        list.Attach(source, 303, 404);
        source.Reply = (_, _, _) => Task.FromResult(new RoomRankPage([new RankEntry(1, "新房间")], 1, false));
        await list.SetVisibleAsync(true);
        reply.SetResult(new RoomRankPage([new RankEntry(1, "旧房间")], 1, false));
        await old.WaitAsync(Timeout);
        Assert.Equal("新房间", Assert.Single(Assert.IsAssignableFrom<IReadOnlyList<RankEntry>>(list.Items)).Name);
        Assert.Equal((303L, 404L, RoomRankKind.GuardWeekly, 1), source.Requests[1]);
        Assert.False(list.IsLoading);
    }

    [Fact]
    public async Task FailedRefreshKeepsPublicRowsAndNeverRevealsTransportDetails()
    {
        ManualClock clock = new();
        RankListViewModel list = new(RoomRankKind.Audience, clock);
        TestRoomRankSource source = new()
        {
            Reply = (_, _, _) => throw new HttpRequestException("sensitive-url")
        };
        list.Attach(source, 101, 202);
        list.SetSummary([new RankEntry(1, "摘要")], true);
        await list.SetVisibleAsync(true);
        Assert.Equal("摘要", list.Items?[0].Name);
        Assert.DoesNotContain("sensitive-url", list.Error);
        await list.RefreshAsync();
        Assert.Single(source.Requests);
        source.Reply = (_, _, _) => Task.FromResult(new RoomRankPage([new RankEntry(1, "名单")], 11, false));
        clock.Advance(5_000);
        await list.RefreshAsync();
        Assert.Null(list.Error);
        source.Reply = (_, _, _) => throw new TimeoutException();
        clock.Advance(5_000);
        await list.RefreshAsync();
        Assert.Equal("名单", list.Items?[0].Name);
        Assert.Contains("超时", list.Error);
        Assert.Equal(3, source.Requests.Count);
        Assert.False(list.IsLoading);
    }
}
