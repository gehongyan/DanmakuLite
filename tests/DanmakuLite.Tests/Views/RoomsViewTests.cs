using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using DanmakuLite.Bilibili.Api;
using DanmakuLite.Models;
using DanmakuLite.ViewModels;
using DanmakuLite.Views;

namespace DanmakuLite.Tests.Views;

[Collection(nameof(WpfCollection))]
public sealed class RoomsViewTests(WpfTestHost host)
{
    private static RoomsView Open(ScriptedRoomDirectory client, Account? account = null)
    {
        RoomsView view = new()
        { SearchDelay = TimeSpan.Zero, FollowingDelay = TimeSpan.Zero };
        view.Open(client, new AppSettings(), account, 0, false);
        return view;
    }

    private static long[] Ids(RoomsView view) =>
        view.Matches.Items.Cast<RoomItem>().Select(item => item.Room.RoomId).Order().ToArray();

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

    private static void Layout(RoomsView view)
    {
        view.Measure(new Size(336, 390));
        view.Arrange(new Rect(0, 0, 336, 390));
        view.UpdateLayout();
    }

    private static IEnumerable<T> Elements<T>(DependencyObject root) where T : FrameworkElement
    {
        if (root is T element)
        {
            yield return element;
        }

        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            foreach (T child in Elements<T>(VisualTreeHelper.GetChild(root, i)))
            {
                yield return child;
            }
        }
    }

    [Fact]
    public Task FollowingCardsWrapTheFullNameWithoutCoveringTheRoomDescription() => host.RunAsync(() =>
    {
        const string name = "WaveThroughTheLongNightAndAcrossTheSea";
        ScriptedRoomDirectory client = new();
        Room room = new(101, 9, name, "模拟直播间", true, null);
        client.QueuePending().SetResult(new RoomPage([room], false));
        RoomsView view = Open(client, new Account(1, "甲", null));
        Layout(view);

        TextBlock label = Assert.Single(Elements<TextBlock>(view.Matches), block => block.Text == name);
        Assert.Equal(TextTrimming.None, label.TextTrimming);
        Assert.Equal(TextWrapping.Wrap, label.TextWrapping);
        Assert.True(label.ActualHeight > label.FontSize * 2);
        TextBlock details = Elements<TextBlock>(view.Matches).Single(block => block.Text.Contains(room.Title));
        Assert.True(label.TranslatePoint(new Point(0, label.ActualHeight), details).Y <= 0);
    });

    [Fact]
    public Task UpdateAppearsAboveSearchAndOnlyStartsOnClick() => host.RunAsync(() =>
    {
        RoomsView view = Open(new ScriptedRoomDirectory());
        int requests = 0;
        view.UpdateRequested += () => requests++;
        Assert.Equal(Visibility.Collapsed, view.UpdateBanner.Visibility);
        view.Query.Text = "101";
        Version version = new(1, 2, 3);
        view.ShowUpdate(version, busy: true);
        Assert.False(view.UpdateNow.IsEnabled);
        view.ShowUpdate(version);
        view.Measure(new Size(334, 397));
        view.Arrange(new Rect(0, 0, 334, 397));
        view.UpdateLayout();
        Assert.Equal(Visibility.Visible, view.UpdateBanner.Visibility);
        Assert.Contains("1.2.3", view.UpdateTitle.Text);
        Assert.True(view.UpdateNow.IsEnabled);
        Assert.True(view.UpdateBanner.TranslatePoint(new Point(0, view.UpdateBanner.ActualHeight), view).Y
            <= view.Query.TranslatePoint(new Point(), view).Y);
        Assert.Equal("101", view.Query.Text);
        Assert.Equal(0, requests);
        Click(view.UpdateNow);
        Assert.Equal(1, requests);
        view.ShowUpdate(null);
        Assert.Equal(Visibility.Collapsed, view.UpdateBanner.Visibility);
    });

    [Fact]
    public Task LaterOnlyDismissesThisVersionForThisRun() => host.RunAsync(() =>
    {
        ScriptedRoomDirectory client = new();
        RoomsView view = Open(client);
        Version version = new(1, 2, 3);
        view.ShowUpdate(version);
        Click(view.UpdateLater);
        Assert.Equal(Visibility.Collapsed, view.UpdateBanner.Visibility);
        view.Open(client, new AppSettings(), null, 0, false);
        view.ShowUpdate(new Version(1, 2, 3));
        Assert.Equal(Visibility.Collapsed, view.UpdateBanner.Visibility);
        view.ShowUpdate(new Version(1, 2, 4));
        Assert.Equal(Visibility.Visible, view.UpdateBanner.Visibility);
        RoomsView nextRun = Open(client);
        nextRun.ShowUpdate(version);
        Assert.Equal(Visibility.Visible, nextRun.UpdateBanner.Visibility);
    });

    [Fact]
    public Task WithNoLiveRoomsScrollingNearTheBottomRequestsOneOfflinePageAtATime() => host.RunAsync(() =>
    {
        ScriptedRoomDirectory client = new();
        client.QueueFollowingPage(true, 0, [], Enumerable.Range(1, 10).Select(i => (long)i).ToArray());
        client.QueueFollowingPage(true, 0, [], Enumerable.Range(11, 10).Select(i => (long)i).ToArray());
        client.QueueFollowingPage(false, 0, [], 21);
        RoomsView view = Open(client, new Account(1, "甲", null));
        Assert.Equal(10, view.Matches.Items.Count);
        Layout(view);
        ScrollViewer scroll = Assert.Single(Elements<ScrollViewer>(view.Matches));
        Assert.True(scroll.ScrollableHeight > 100);
        scroll.ScrollToVerticalOffset(20);
        view.UpdateLayout();
        Assert.Equal([1], client.FollowingPages);
        scroll.ScrollToVerticalOffset(scroll.ScrollableHeight - 20);
        view.UpdateLayout();
        Assert.Equal([1, 2], client.FollowingPages);
        Assert.Equal(20, view.Matches.Items.Count);
        Assert.True(scroll.VerticalOffset > 20);
        scroll.ScrollToVerticalOffset(scroll.ScrollableHeight);
        view.UpdateLayout();
        Assert.Equal([1, 2, 3], client.FollowingPages);
        Assert.Equal(21, view.Matches.Items.Count);
    });

    [Fact]
    public Task RequestingLoginAfterGuestRestrictionDoesNotShowAnEmptyResult() => host.RunAsync(() =>
    {
        ScriptedRoomDirectory client = new();
        client.QueuePending().SetException(new BilibiliException(-352, "受限"));
        RoomsView view = Open(client);
        view.Query.Text = "晚间";
        Assert.Equal(Visibility.Visible, view.ErrorText.Visibility);
        Assert.Equal(Visibility.Visible, view.ReLogin.Visibility);
        Assert.Equal(Visibility.Collapsed, view.NoResults.Visibility);
        view.Query.Clear();
        Assert.Equal(Visibility.Collapsed, view.ReLogin.Visibility);
        Assert.Equal(Visibility.Visible, view.Guest.Visibility);
    });

    [Fact]
    public Task FollowingLoadsAllDistinctLiveRoomsThenRevealsCachedOfflineRoomsBeforePaging() => host.RunAsync(() =>
    {
        ScriptedRoomDirectory client = new();
        client.QueueFollowingPage(true, 4, [101, 102], 103, 105);
        client.QueueFollowingPage(true, 4, [102, 103], 106);
        client.QueueFollowingPage(true, 4, [104]);
        client.QueueFollowingPage(false, 4, [], 107);
        RoomsView view = Open(client, new Account(1, "甲", null));
        Assert.Equal([1, 2, 3], client.FollowingPages);
        Assert.Equal([101L, 102L, 103L, 104L], Ids(view));
        Assert.All(view.Matches.Items.Cast<RoomItem>(), item => Assert.True(item.Room.IsLive));
        Assert.Equal(Visibility.Visible, view.LoadMore.Visibility);
        Click(view.LoadMore);
        Assert.Equal([1, 2, 3], client.FollowingPages);
        Assert.Equal([101L, 102L, 103L, 104L, 105L, 106L], Ids(view));
        Click(view.LoadMore);
        Assert.Equal([1, 2, 3, 4], client.FollowingPages);
        Assert.Equal(7, view.Matches.Items.Count);
        Assert.Equal(Visibility.Collapsed, view.LoadMore.Visibility);
        Assert.Empty(client.Searches);
    });

    [Fact]
    public Task WithoutALiveCountOnlyAllLivePagesContinueAutomaticallyAndRefreshRestarts() => host.RunAsync(() =>
    {
        ScriptedRoomDirectory client = new();
        client.QueuePage(true, 101);
        client.QueueFollowingPage(true, null, [102], 103);
        client.QueuePage(true, 201);
        client.QueueFollowingPage(false, null, [202], 203);
        RoomsView view = Open(client, new Account(1, "甲", null));
        Assert.Equal([1, 2], client.FollowingPages);
        Assert.Equal([101L, 102L], Ids(view));
        Click(view.Refresh);
        Assert.Equal([1, 2, 1, 2], client.FollowingPages);
        Assert.Equal([201L, 202L], Ids(view));
        Assert.Equal(Visibility.Visible, view.LoadMore.Visibility);
        Click(view.LoadMore);
        Assert.Equal([201L, 202L, 203L], Ids(view));
        Assert.Equal([1, 2, 1, 2], client.FollowingPages);
        Assert.Equal(Visibility.Collapsed, view.LoadMore.Visibility);
    });

    [Fact]
    public Task FailedPrefetchKeepsTheFirstPageAndRetriesOnlyTheMissingPage() => host.RunAsync(() =>
    {
        ScriptedRoomDirectory client = new();
        client.QueueFollowingPage(true, 11, Enumerable.Range(1, 10).Select(i => (long)i).ToArray());
        client.QueuePending().SetException(new TimeoutException());
        client.QueueFollowingPage(true, 11, [10, 11], 12);
        RoomsView view = new()
        { FollowingDelay = TimeSpan.Zero };
        view.Open(client, new AppSettings { Stars = [11] }, new Account(1, "甲", null), 0, false);
        Assert.Equal(10, view.Matches.Items.Count);
        Assert.Equal(Visibility.Visible, view.ErrorText.Visibility);
        Assert.True(view.LoadMore.IsEnabled);
        Click(view.LoadMore);
        Assert.Equal([1, 2, 2], client.FollowingPages);
        Assert.Equal(Visibility.Collapsed, view.ErrorText.Visibility);
        Assert.Equal(11, view.Matches.Items.Count);
        Assert.Equal(11, Assert.IsType<RoomItem>(view.Matches.Items[0]).Room.RoomId);
        Assert.Contains("直播中 11", view.CountLabel.Text);
    });

    [Fact]
    public Task RepeatedPageStopsAutomaticRequestsEvenIfTheTotalIsStale() => host.RunAsync(() =>
    {
        ScriptedRoomDirectory client = new();
        client.QueueFollowingPage(true, 3, [101, 102]);
        client.QueueFollowingPage(true, 3, [101, 102]);
        RoomsView view = Open(client, new Account(1, "甲", null));
        Assert.Equal([1, 2], client.FollowingPages);
        Assert.Equal([101L, 102L], Ids(view));
        Assert.True(view.LoadMore.IsEnabled);
        Assert.Equal(Visibility.Visible, view.LoadMore.Visibility);
    });

    [Fact]
    public async Task LivePrefetchKeepsRoomsClickableAndResumesAfterClearingSearch()
    {
        ScriptedRoomDirectory client = new();
        client.QueueFollowingPage(true, 2, [101]);
        TaskCompletionSource<RoomPage> stale = client.QueuePending();
        client.QueuePage(false, 201);
        client.QueueFollowingPage(true, 2, [102]);
        RoomsView view = await host.CreateAsync(() =>
        {
            RoomsView current = Open(client, new Account(1, "甲", null));
            Assert.Equal([1, 2], client.FollowingPages);
            Assert.DoesNotContain("加载中", current.CountLabel.Text);
            Assert.True(current.Query.IsEnabled);
            Layout(current);
            Button choose = Assert.Single(Elements<Button>(current.Matches), button => button.Content is DockPanel);
            Assert.True(choose.IsEnabled);
            long selected = 0;
            current.Selected += id => selected = id;
            Click(choose);
            Assert.Equal(101, selected);

            CancellationToken request = client.LastRequest;
            current.Query.Text = "主播";
            Assert.True(request.IsCancellationRequested);
            Assert.Equal([201L], Ids(current));
            current.Query.Clear();
            Assert.Equal([1, 2, 2], client.FollowingPages);
            return current;
        });
        stale.SetResult(ScriptedRoomDirectory.Page(false, 199));
        await host.RunAsync(() => Assert.Equal([101L, 102L], Ids(view)));
    }

    [Fact]
    public Task GuestCanPageThroughPublicResultsAndReturnToLogin() => host.RunAsync(() =>
    {
        ScriptedRoomDirectory client = new();
        client.QueuePage(true, 201);
        client.QueuePage(false, 201, 202);
        RoomsView view = Open(client);
        Assert.Equal(Visibility.Visible, view.Guest.Visibility);
        view.Query.Text = "晚间";
        Assert.Equal(Visibility.Collapsed, view.Guest.Visibility);
        Assert.Equal(Visibility.Visible, view.Matches.Visibility);
        Assert.Equal([201L], Ids(view));
        Click(view.LoadMore);
        Assert.Equal([("晚间", 1), ("晚间", 2)], client.Searches);
        Assert.Equal([201L, 202L], Ids(view));
        Assert.Equal(Visibility.Collapsed, view.LoadMore.Visibility);
        view.Query.Clear();
        Assert.Equal(Visibility.Visible, view.Guest.Visibility);
        Assert.True(view.Login.IsEnabled);
        Assert.Empty(Ids(view));
        Assert.Empty(client.FollowingPages);
    });

    [Fact]
    public async Task LateSearchResultsCannotReplaceANewKeywordOrRestoredFollowings()
    {
        ScriptedRoomDirectory client = new();
        client.QueueFollowingPage(true, 1, [101]);
        TaskCompletionSource<RoomPage> stale = client.QueuePending();
        client.QueuePage(false, 202);
        TaskCompletionSource<RoomPage> cleared = client.QueuePending();
        RoomsView view = await host.CreateAsync(() =>
        {
            RoomsView current = Open(client, new Account(1, "甲", null));
            current.Query.Text = "主播1";
            CancellationToken request = client.LastRequest;
            current.Query.Text = "主播2";
            Assert.True(request.IsCancellationRequested);
            Assert.Equal([202L], Ids(current));
            return current;
        });
        stale.SetResult(ScriptedRoomDirectory.Page(true, 199));
        await host.RunAsync(() =>
        {
            Assert.Equal([202L], Ids(view));
            view.Query.Text = "主播3";
            CancellationToken request = client.LastRequest;
            view.Query.Clear();
            Assert.True(request.IsCancellationRequested);
        });
        cleared.SetResult(ScriptedRoomDirectory.Page(false, 303));
        await host.RunAsync(() =>
        {
            Assert.Equal([101L], Ids(view));
            Assert.Equal(Visibility.Visible, view.LoadMore.Visibility);
            Assert.Equal([1], client.FollowingPages);
            Assert.Equal([("主播1", 1), ("主播2", 1), ("主播3", 1)], client.Searches);
        });
    }

    [Fact]
    public Task ExactAnchorNameComesBeforeTitleMatchesWhenEnteringWithGo() => host.RunAsync(() =>
    {
        ScriptedRoomDirectory client = new();
        client.QueuePage(false, 201, 202, 203);
        RoomsView view = Open(client);
        long selected = 0;
        view.Selected += room => selected = room;
        view.Query.Text = "主播202";
        Click(view.Go);
        Assert.Equal(202, selected);
        Assert.Equal([202L, 201L, 203L], view.Matches.Items.Cast<RoomItem>().Select(item => item.Room.RoomId));
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task LeavingCancelsPrefetchAndOnlyTheSameAccountResumesIt(bool changeAccount)
    {
        ScriptedRoomDirectory client = new();
        client.QueueFollowingPage(true, 2, [101]);
        TaskCompletionSource<RoomPage> stale = client.QueuePending();
        client.QueuePage(false, 909);
        RoomsView view = await host.CreateAsync(() =>
        {
            Account account = new(1, "甲", null);
            RoomsView current = Open(client, account);
            CancellationToken request = client.LastRequest;
            if (!changeAccount)
            {
                current.StopLoading();
                Assert.True(request.IsCancellationRequested);
            }
            current.Open(client, new AppSettings(), changeAccount ? new Account(2, "乙", null) : account, 0, false);
            Assert.True(request.IsCancellationRequested);
            return current;
        });
        stale.SetResult(ScriptedRoomDirectory.Page(false, 102));
        await host.RunAsync(() =>
        {
            Assert.Equal([1, 2, changeAccount ? 1 : 2], client.FollowingPages);
            long[] expected = changeAccount ? [909L] : [101L, 909L];
            Assert.Equal(expected, Ids(view));
            Assert.Equal(Visibility.Collapsed, view.LoadMore.Visibility);
        });
    }

    [Fact]
    public Task NumberAndLinkGoDirectlyToTheRoomWithoutSearching() => host.RunAsync(() =>
    {
        ScriptedRoomDirectory client = new();
        RoomsView view = Open(client);
        List<long> selected = new();
        view.Selected += selected.Add;
        view.Query.Text = "123";
        Click(view.Go);
        view.Query.Text = "https://live.bilibili.com/blanc/456?from=share";
        using HwndSource source = new(new HwndSourceParameters("Query") { WindowStyle = 0 });
        KeyEventArgs enter = new(Keyboard.PrimaryDevice, source, 0, Key.Enter) { RoutedEvent = Keyboard.KeyDownEvent };
        view.Query.RaiseEvent(enter);
        Assert.True(enter.Handled);
        Assert.Equal([123L, 456L], selected);
        Assert.Empty(client.Searches);
        Assert.Empty(client.FollowingPages);
    });
}
