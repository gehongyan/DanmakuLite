using System.Net.Http;
using DanmakuLite.Bilibili.Api;
using DanmakuLite.Presentation;
using DanmakuLite.Services.Rooms;
using DanmakuLite.Tests.Shared;

namespace DanmakuLite.Tests.Services;

public sealed class ComposerSessionTests
{
    [Fact]
    public async Task OnlyLoadingOrSearchingTheMedalPanelNeedsItsOwnCatalog()
    {
        ManualClock time = new();
        ComposerStub api = new();
        api.AddMedals(30);
        using ComposerSession session = api.Open(time);
        Assert.Equal(0, api.WallRequests);
        Assert.Equal(0, api.OptionRequests);
        Assert.Equal(0, api.PolicyRequests);

        MedalSelection selection = session.Medals;
        await selection.LoadAsync();
        Assert.False(selection.HasMore);
        Assert.Equal(33, selection.Visible.Count);
        Assert.Equal([1L, 2L], selection.Visible.Take(2).Select(item => item.Id));
        selection.Search("  HOST19 ");
        Assert.Equal(19, Assert.Single(selection.Visible).Id);
        selection.Search("星光");
        Assert.True(Assert.Single(selection.Visible).Worn);
        await selection.LoadAsync();
        Assert.Equal(1, api.WallRequests);
        Assert.Equal(0, api.Reads);
        Assert.Equal(0, api.OptionRequests);

        time.Advance(30_000);
        await selection.LoadAsync();
        Assert.Equal(2, api.WallRequests);
        Assert.Equal(1, api.Reads);
    }

    [Fact]
    public async Task MoreOnlyLoadsNearTheEndAndPreservesEarlierRows()
    {
        ComposerStub api = new();
        api.AddMedals(212);
        using ComposerSession session = api.Open();
        MedalSelection medals = session.Medals;
        ComposerPanelModel panel = new(medals);
        panel.Open();
        Assert.Equal(50, medals.Visible.Count);
        OwnedMedal first = medals.Visible[0];
        panel.Scrolled(500);
        Assert.Equal(1, api.WallRequests);
        for (int i = 0; i < 4; i++)
        {
            panel.Scrolled(45);
        }
        Assert.Same(first, medals.Visible[0]);
        Assert.Equal(215, medals.Visible.Select(item => item.Id).Distinct().Count());
        Assert.False(medals.HasMore);
        await medals.LoadMoreAsync();
        Assert.Equal(5, api.WallRequests);
        Assert.Equal(1, api.PreferenceRequests);
        Assert.Equal(0, api.OptionRequests);
        panel.Close();
    }

    [Fact]
    public async Task EmptySearchRetriesTheFailedPageWithoutResettingTheCatalog()
    {
        ComposerStub api = new() { PageSize = 2 };
        using ComposerSession session = api.Open();
        MedalSelection medals = session.Medals;
        ComposerPanelModel panel = new(medals);
        panel.Open();
        api.OnPage = (_, _) => Task.FromException<MedalPage>(new HttpRequestException());
        medals.Search("汽水");
        await medals.LoadMoreAsync();
        Assert.Empty(medals.Visible);
        Assert.True(panel.Failed);
        api.OnPage = null;
        panel.Reload();
        Assert.False(panel.Failed);
        Assert.Equal(3, Assert.Single(medals.Visible).Id);
        Assert.Equal(1, api.PreferenceRequests);
        Assert.Equal(3, api.WallRequests);
        panel.Close();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task OneClickDuringPagingSurvivesUnlessTheRoomIsClosed(bool leave)
    {
        ComposerStub api = new() { PageSize = 2 };
        using ComposerSession session = api.Open();
        MedalSelection medals = session.Medals;
        await medals.LoadAsync();
        TaskCompletionSource<MedalPage> pending = new(TaskCreationOptions.RunContinuationsAsynchronously);
        api.OnPage = (_, _) => pending.Task;
        Task page = medals.LoadMoreAsync();
        Task change = medals.ChangeAsync(medals.Visible[0]);
        await medals.ChangeAsync(medals.Visible[1]);
        Assert.Empty(api.Changes);
        if (leave)
        {
            session.Dispose();
        }
        pending.SetResult(new MedalPage([api.Wall[2]], null));
        await Task.WhenAll(page, change);
        if (leave)
        {
            Assert.Empty(api.Changes);
        }
        else
        {
            Assert.Equal((1L, true), Assert.Single(api.Changes));
        }
    }

    [Fact]
    public async Task RequestsDoNotOverlapAndDuplicateRowsAreIgnored()
    {
        ComposerStub api = new() { PageSize = 2 };
        using ComposerSession session = api.Open();
        MedalSelection medals = session.Medals;
        await medals.LoadAsync();
        TaskCompletionSource<MedalPage> pending = new(TaskCreationOptions.RunContinuationsAsynchronously);
        api.OnPage = (_, _) => pending.Task;
        Task read = medals.LoadMoreAsync();
        await medals.LoadMoreAsync();
        Assert.Equal(2, api.WallRequests);
        pending.SetResult(new MedalPage([api.Wall[1], api.Wall[2]], new MedalCursor(3)));
        await read;
        Assert.Equal(3, medals.Visible.Count);
        await medals.LoadMoreAsync();
        Assert.False(medals.HasMore);
        Assert.Equal(3, medals.Visible.Count);
    }

    [Fact]
    public async Task RoomOverridePreventsOpeningTheCatalogAndRejectsAlreadyVisibleCommands()
    {
        ComposerStub api = new();
        using ComposerSession session = api.Open();
        MedalSelection medals = session.Medals;
        await medals.LoadAsync();
        OwnedMedal old = medals.Visible.First();
        medals.Apply(new RoomMedals(ComposerStub.Sky, 1, 0, 10, 20, true));
        Assert.Contains("本房间", medals.Hint);
        Assert.False(medals.CanChange);
        await medals.ChangeAsync(old);
        Assert.Empty(api.Changes);

        api.Current = new RoomMedals(ComposerStub.Sky, 1, 0, 10, 20, true);
        using ComposerSession second = api.Open();
        await second.Medals.LoadAsync();
        Assert.Equal(1, api.PreferenceRequests);
        Assert.Equal(1, api.WallRequests);
        Assert.NotNull(second.Medals.Restriction);
        Assert.Empty(second.Medals.Visible);
    }

    [Fact]
    public async Task PersonalPreferenceDoesNotLoadTheWallAndDoesNotAffectStyles()
    {
        ComposerStub api = new() { PreferRoom = true };
        using ComposerSession session = api.Open();
        await session.Medals.LoadAsync();
        Assert.False(session.Medals.CanChange);
        Assert.Contains("优先展示", session.Medals.Hint);
        Assert.Equal(0, api.WallRequests);
        await session.Medals.ChangeAsync(api.Wall.First());
        Assert.Empty(api.Changes);
        await session.Styles.LoadAsync();
        Assert.Equal(1, api.OptionRequests);
    }

    [Fact]
    public async Task LocalDisplayWithDifferentAccountWearingIsReadOnlyEvenWhenProfileReportedBothAsLocal()
    {
        ComposerStub api = new() { Current = new RoomMedals(ComposerStub.Sky, 1, 1) };
        using ComposerSession session = api.Open();
        await session.Medals.LoadAsync();
        Assert.False(session.Medals.CanChange);
        await session.Medals.ChangeAsync(session.Medals.Visible.First());
        Assert.Empty(api.Changes);
        Assert.Empty(api.Messages);
    }

    [Fact]
    public async Task ARestrictionReportedAfterTheWriteShowsTheReasonWithoutASuccessToast()
    {
        ComposerStub api = new();
        using ComposerSession session = api.Open();
        await session.Medals.LoadAsync();
        api.OnRead = _ => Task.FromResult(new RoomMedals(ComposerStub.Sky, 1, 0, 10, 20, true));
        await session.Medals.ChangeAsync(session.Medals.Visible.Last());
        Assert.Single(api.Changes);
        Assert.NotNull(session.Medals.Restriction);
        Assert.Empty(api.Messages);
    }

    [Fact]
    public async Task SearchFetchesOnlyTheMissingPagesAndStopsWhenClosed()
    {
        ComposerStub api = new();
        api.AddMedals(107);
        using ComposerSession session = api.Open();
        ComposerPanelModel panel = new(session.Medals);
        TaskCompletionSource found = new(TaskCreationOptions.RunContinuationsAsynchronously);
        panel.Changed += () =>
        {
            if (!panel.Busy && session.Medals.Visible is [{ Id: 110 }])
            {
                found.TrySetResult();
            }
        };
        panel.Open();
        session.Medals.Search("Host109");
        session.Medals.Search("Host110");
        await found.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(3, api.WallRequests);
        panel.Close();

        using ComposerSession second = api.Open();
        ComposerPanelModel closed = new(second.Medals);
        closed.Open();
        second.Medals.Search("not-found");
        closed.Close();
        await Task.Delay(420);
        Assert.Equal(4, api.WallRequests);
    }

    [Fact]
    public async Task WearAndTakeOffUseConfirmedRoomDisplayAndRejectStaleButtons()
    {
        ComposerStub api = new();
        using ComposerSession session = api.Open();
        Action<ComposerProfile> late = session.ObserveProfile();
        ComposerProfile old = api.Profile;
        MedalSelection selection = session.Medals;
        await selection.LoadAsync();
        OwnedMedal item = selection.Visible.First();
        api.OnRead = _ => Task.FromResult(new RoomMedals(ComposerStub.Star, 2, item.Id));
        await selection.ChangeAsync(item);
        Assert.Equal(ComposerStub.Star, selection.Current?.Display);
        Assert.True(selection.Visible.First().Worn);
        await selection.ChangeAsync(item);
        Assert.Single(api.Changes);
        api.OnRead = null;
        await selection.ChangeAsync(selection.Visible.First());
        late(old);

        Assert.Equal([(1L, true), (1L, false)], api.Changes);
        Assert.Equal(2, api.Reads);
        Assert.Equal(new RoomMedals(null, 0, 0), selection.Current);
        Assert.DoesNotContain(selection.Visible, medal => medal.Worn);
    }

    [Fact]
    public async Task StyleOnlyChangesAfterConfirmationAndIgnoresLockedInvalidAndRepeatedRequests()
    {
        ComposerStub api = new();
        using ComposerSession session = api.Open();
        Action<ComposerProfile> late = session.ObserveProfile();
        StyleSelection selection = session.Styles;
        await selection.SetModeAsync(4);
        await selection.LoadAsync();
        await selection.SetModeAsync(5);
        await selection.SetModeAsync(1);
        await selection.SetColorAsync(0x9966ff);
        await selection.SetColorAsync(0x123456);
        Assert.Empty(api.Modes);
        Assert.Empty(api.Colors);

        TaskCompletionSource response = new(TaskCreationOptions.RunContinuationsAsynchronously);
        api.OnColor = _ => response.Task;
        Task save = selection.SetColorAsync(0xff7199);
        Assert.True(session.Saving);
        Assert.Equal(api.Profile.Style, selection.Current);
        await selection.SetModeAsync(4);
        Assert.Empty(api.Modes);
        response.SetResult();
        await save;
        Assert.False(session.Saving);
        await selection.SetModeAsync(4);
        late(api.Profile);
        Assert.Equal(new DanmakuStyle(0xff7199, 4), selection.Current);
        Assert.Equal([4], api.Modes);
        Assert.Equal([0xff7199], api.Colors);
        Assert.Equal(0, api.WallRequests);
    }

    [Fact]
    public async Task LaterProfileFillsTheUnchangedPositionWithoutUndoingTheNewColor()
    {
        ComposerStub api = new();
        using ComposerSession session = api.Open();
        Action<ComposerProfile> delayed = session.ObserveProfile();
        await session.Styles.LoadAsync();
        await session.Styles.SetColorAsync(0xff7199);
        delayed(new ComposerProfile(80, new DanmakuStyle(0xffffff, 4)));
        Assert.Equal(new DanmakuStyle(0xff7199, 4), session.Styles.Current);
    }

    [Fact]
    public async Task ConfirmedAccountChangeIsKeptWhenTheDisplayReadFails()
    {
        ManualClock clock = new();
        ComposerStub api = new() { OnRead = _ => Task.FromException<RoomMedals>(new HttpRequestException()) };
        api.AddMedals(52);
        using ComposerSession session = api.Open(clock);
        ComposerPanelModel panel = new(session.Medals);
        panel.Open();
        Assert.True(session.Medals.HasMore);
        await session.Medals.ChangeAsync(session.Medals.Visible.First());
        Assert.Null(session.Medals.Current);
        Assert.True(session.Medals.Visible.First().Worn);
        Assert.Contains("未能核实", session.Medals.Error);
        Assert.Contains("请刷新", Assert.Single(api.Messages));
        api.OnRead = null;
        clock.Advance(1000);
        panel.Reload();
        panel.Close();
        Assert.Single(api.Changes);
        Assert.Equal(ComposerStub.Sky, session.Medals.Current?.Display);
        Assert.Null(session.Medals.Error);
    }

    [Fact]
    public async Task RejectedSavePreservesThePriorSelectionAndDoesNotRetry()
    {
        ComposerStub api = new() { OnColor = _ => Task.FromException(new BilibiliException(-352, "未解锁")) };
        using ComposerSession session = api.Open();
        await session.Styles.LoadAsync();
        await session.Styles.SetColorAsync(0xffffff);

        Assert.Equal(api.Profile.Style, session.Styles.Current);
        Assert.Equal("未解锁", session.Styles.Error);
        Assert.Equal(["未解锁"], api.Messages);
        Assert.Single(api.Colors);
        Assert.Equal(0, api.Expired);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AClosedSessionIgnoresLateSuccessAndLoginErrors(bool success)
    {
        TaskCompletionSource response = new(TaskCreationOptions.RunContinuationsAsynchronously);
        CancellationToken captured = default;
        ComposerStub api = new()
        {
            OnColor = token =>
            {
                captured = token;
                return response.Task;
            }
        };
        ComposerSession session = api.Open();
        await session.Styles.LoadAsync();
        Task request = session.Styles.SetColorAsync(0xffffff);
        session.Dispose();
        Assert.True(captured.IsCancellationRequested);
        if (success)
        {
            response.SetResult();
        }
        else
        {
            response.SetException(new BilibiliException(-101, "旧登录"));
        }
        await request;

        Assert.Empty(api.Messages);
        Assert.Equal(0, api.Expired);
        Assert.Equal(api.Profile.Style, session.Styles.Current);
    }

    [Fact]
    public async Task LikeBatchCountsOnlyManualClicksOutsideCooldownAndStopsAtLimit()
    {
        ManualClock clock = new();
        ComposerStub api = new();
        using ComposerSession session = api.Open(clock);
        Task batch = session.Likes.TapAsync();
        Assert.Equal(1, session.Likes.Pending);
        clock.Advance(349);
        await session.Likes.TapAsync();
        Assert.Equal(1, session.Likes.Pending);
        clock.Advance(1);
        await session.Likes.TapAsync();
        Assert.Equal(2, session.Likes.Pending);
        Assert.Empty(api.Likes);
        clock.Advance(350);
        await session.Likes.TapAsync();
        await batch.WaitAsync(TimeSpan.FromSeconds(2));

        Assert.Equal([3], api.Likes);
        Assert.Equal("为主播点赞", session.Likes.Hint);
        Assert.Equal(0, session.Likes.Pending);
        Assert.Equal(1, api.PolicyRequests);
    }

    [Fact]
    public async Task SingleClickUsesTheReportingWindowAndAFailedPostIsNotRepeated()
    {
        ComposerStub api = new() { OnLike = _ => Task.FromException(new HttpRequestException()) };
        api.Policy = api.Policy with { ReportAfter = TimeSpan.FromMilliseconds(10) };
        using ComposerSession session = api.Open();
        await session.Likes.TapAsync().WaitAsync(TimeSpan.FromSeconds(2));

        Assert.Equal([1], api.Likes);
        Assert.Equal("为主播点赞", session.Likes.Hint);
        Assert.True(session.Likes.Enabled);
        Assert.Single(api.Messages);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task PendingLikesAreDroppedOnRoomChangeOrEndOfBroadcast(bool leavingRoom)
    {
        ComposerStub api = new();
        using ComposerSession session = api.Open();
        Task request = session.Likes.TapAsync();
        if (leavingRoom)
        {
            session.Dispose();
        }
        else
        {
            session.Likes.SetLive(false);
        }

        await request.WaitAsync(TimeSpan.FromSeconds(2));
        Assert.Empty(api.Likes);
        Assert.Empty(api.Messages);
        Assert.False(session.Likes.Enabled);
    }

    [Fact]
    public async Task NoLikesWhileOfflineOrBlocked()
    {
        ComposerStub api = new();
        api.Policy = api.Policy with { Blocked = true };
        using ComposerSession session = api.Open(live: false);
        await session.Likes.TapAsync();
        Assert.Equal(0, api.PolicyRequests);
        session.Likes.SetLive(true);
        await session.Likes.TapAsync();
        Assert.Empty(api.Likes);
        Assert.Single(api.Messages);
    }
}
