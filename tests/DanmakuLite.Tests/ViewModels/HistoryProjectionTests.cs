using DanmakuLite.Bilibili.Messages;
using DanmakuLite.Models;
using DanmakuLite.Models.Layout;
using DanmakuLite.Models.Settings;
using DanmakuLite.ViewModels;
using DanmakuLite.ViewModels.Messages;

namespace DanmakuLite.Tests.ViewModels;

public sealed class HistoryProjectionTests
{
    private const FeedGroup Paid = FeedGroup.Gift | FeedGroup.SuperChat;
    private readonly MessageTimeline _timeline = new();
    private readonly AppSettings _settings = new();
    private readonly FeedProjection _feed = new();
    private readonly PaneFeed _tabs = new(FeedGroup.Messages);

    public HistoryProjectionTests()
    {
        _settings.SwitchPreset(DisplayPreset.Streamer);
        _settings.ChatLayout = new ChatLayout { Columns = 1 };
        _settings.KeepImportantUnread = false;
        Apply();
        _feed.Attach(_timeline, 0);
    }

    private void Apply()
    {
        HistoryLimits.Apply(_timeline, _settings);
        _feed.Subscriptions.Apply(_settings, _timeline);
        _feed.Invalidate();
    }

    private void Add(MessageKind kind, int count = 1)
    {
        for (int i = 0; i < count; i++)
        {
            long id = _timeline.LastSequence + 1;
            _timeline.Accept(new LiveMessage(kind, "观众", "消息", DateTimeOffset.UnixEpoch, id.ToString()));
        }
    }

    private List<ChatLine> Tab(FeedGroup? selected = null)
    {
        _feed.Filter = selected;
        _feed.Invalidate();
        _feed.Refresh([_tabs], false, null, true);
        return _tabs.Snapshot;
    }

    private void Split(params PaneFeed[] panes)
    {
        _feed.Filter = null;
        _feed.Invalidate();
        _feed.Refresh(panes, true, null, true);
    }

    [Fact]
    public void SingleTabRescuesOldGiftsWithoutChangingAllTabBadgesOrMarkingThemRead()
    {
        Add(MessageKind.Gift, 65);
        Add(MessageKind.Chat, 2000);
        List<ChatLine> all = Tab();
        Assert.Equal(500, all.Count);
        Assert.Equal("1566", all[0].Id);
        Assert.Equal(0, _feed.AllTabUnread);
        Assert.Equal(50, _feed.Unread(FeedGroup.Gift));
        Assert.Equal(50, _feed.TotalUnread);

        _feed.MarkRead(FeedGroup.Messages);
        List<ChatLine> gifts = Tab(FeedGroup.Gift);
        Assert.Equal(50, gifts.Count);
        Assert.Equal("16", gifts[0].Id);
        Assert.All(gifts, gift => Assert.True(gift.IsUnread));
        _feed.MarkRead(FeedGroup.Gift);
        Assert.All(Tab(FeedGroup.Gift), gift => Assert.True(gift.IsMarkedRead));
        Assert.Equal(0, _feed.TotalUnread);
        Assert.Equal(500, Tab().Count);
    }

    [Fact]
    public void CombinedPanelKeepsItsNewestFiveHundredAndNeverAddsAnOldGiftToTheFront()
    {
        PaneFeed paid = new(Paid);
        Split(paid);
        Add(MessageKind.Gift);
        Add(MessageKind.Chat, 2000);
        Split(paid);
        ChatLine gift = Assert.Single(paid.Snapshot);
        Assert.True(gift.IsUnread);
        Add(MessageKind.SuperChat, 500);
        Add(MessageKind.Chat, 2000);
        Split(paid);
        Assert.Equal(500, paid.Snapshot.Count);
        Assert.Equal(500, paid.UnreadCount);
        Assert.All(paid.Snapshot, line => Assert.Equal(MessageKind.SuperChat, line.Entry.Message.Kind));
        Assert.Equal(501, _timeline.ReadActivity().ExtraHistory);
        _feed.MarkRead(Paid);
        Assert.True(gift.IsUnread);
        Split(paid);
        Assert.Equal(0, paid.UnreadCount);

        Assert.Same(gift, Assert.Single(Tab(FeedGroup.Gift)));
        Assert.Equal(51, _timeline.ReadActivity().ExtraHistory);
        Assert.Equal(50, Tab(FeedGroup.SuperChat).Count);
        _feed.MarkAllRead();
        Assert.True(gift.IsMarkedRead);
    }

    [Fact]
    public void SavedFloatingPanelSurvivesTemporaryNarrowModeAndReleasesRowsWhenRemoved()
    {
        _settings.ChatLayout = new ChatLayout
        {
            Workspace = new WorkspaceLayout(new PaneNode(FeedGroup.All & ~Paid), [new FloatingPane(Paid, 0, 0)])
        };
        Apply();
        Add(MessageKind.Gift, 250);
        Add(MessageKind.SuperChat, 300);
        Add(MessageKind.Chat, 700);
        Assert.Equal(500, Tab().Count);
        Assert.Equal(500, _timeline.ReadActivity().ExtraHistory);
        PaneFeed floating = new(Paid);
        Split(floating);
        Assert.Equal(500, floating.Snapshot.Count);
        Assert.Equal("51", floating.Snapshot[0].Id);
        Assert.Equal("550", floating.Snapshot[^1].Id);
        Assert.Equal(50, Tab(FeedGroup.Gift).Count);
        Assert.Equal(500, _timeline.ReadActivity().ExtraHistory);
        _settings.ChatLayout = new ChatLayout { Columns = 1 };
        Apply();
        Assert.Equal(100, _timeline.ReadActivity().ExtraHistory);
        _settings.HistoryMinimum = 0;
        Apply();
        Assert.Equal(0, _timeline.ReadActivity().ExtraHistory);
        Assert.Empty(Tab(FeedGroup.Gift));
        Assert.Equal(500, Tab().Count);
    }

    [Fact]
    public void CustomMixedTabAndOriginalCategoryShareOneRowAndReadAndPinState()
    {
        FeedGroup custom = EventGroup.NextId([]);
        _settings.ChatLayout = _settings.ChatLayout.SaveGroup(new EventGroup(custom,
            "感谢", [LiveEventKind.Gift, LiveEventKind.SuperChat]));
        Apply();
        Add(MessageKind.Gift, 300);
        Add(MessageKind.SuperChat, 300);
        Add(MessageKind.Chat, 700);
        List<ChatLine> combined = Tab(custom);
        Assert.Equal(500, combined.Count);
        ChatLine lastGift = combined[199];
        Assert.Equal("300", lastGift.Id);
        Assert.Same(lastGift, Tab(FeedGroup.Gift)[^1]);
        Assert.Equal(50, _timeline.Read(MessageKind.Gift).Length);
        Assert.Equal(500, _feed.Unread(custom));
        Assert.Equal(50, _feed.Unread(FeedGroup.Gift));
        // 尚未查看的「全部」里还有 500 条即读弹幕，礼物同时命中两个分类仍只算一次。
        Assert.Equal(1000, _feed.TotalUnread);
        Assert.Equal(500, _feed.AllTabUnread);
        Assert.Equal(500, Tab().Count);
        Assert.Equal(500, _feed.TotalUnread);
        Assert.Equal(0, _feed.AllTabUnread);
        _feed.ToggleRead(lastGift);
        Assert.True(Tab(custom)[199].IsMarkedRead);
        Assert.Null(_feed.SetPin(lastGift, true));
        Assert.Same(lastGift, Tab()[0]);
        Assert.Same(lastGift, Assert.Single(_tabs.Pinned));
        Assert.Null(_feed.SetPin(lastGift, false));
        Assert.DoesNotContain(lastGift, Tab());
        Assert.Equal(500, _timeline.ReadActivity().ExtraHistory);
        _settings.ChatLayout = _settings.ChatLayout.DeleteGroup(custom);
        Apply();
        Assert.Equal(100, _timeline.ReadActivity().ExtraHistory);
    }

    [Fact]
    public void ReattachingInSingleModeReleasesTemporaryCombinationsAndDoesNotRecoverExpiredRows()
    {
        _settings.HistoryMinimum = 0;
        Apply();
        PaneFeed combined = new(Paid);
        Split(combined);
        Add(MessageKind.Gift, 150);
        Add(MessageKind.Chat, 500);
        Split(combined);
        Assert.Equal(150, combined.Snapshot.Count);
        Assert.Equal(150, _timeline.ReadActivity().ExtraHistory);
        Assert.Empty(_timeline.Read(MessageKind.Gift));

        _feed.Attach(_timeline, 0);
        Assert.Equal(500, Tab().Count);
        Assert.Equal(0, _timeline.ReadActivity().ExtraHistory);
        Add(MessageKind.SuperChat);
        Split(combined);
        Assert.Equal("651", Assert.Single(combined.Snapshot).Id);
    }

    [Fact]
    public void MovingEventsToCustomTabKeepsOneCombinedHistoryWhenSingleCategoryReservationIsDisabled()
    {
        _settings.HistoryMinimum = 0;
        FeedGroup custom = EventGroup.NextId([]);
        _settings.ChatLayout = _settings.ChatLayout.SaveGroup(new EventGroup(custom,
            "感谢", [LiveEventKind.Gift, LiveEventKind.SuperChat], KeepOriginal: false));
        Apply();
        Add(MessageKind.Gift, 240);
        Add(MessageKind.SuperChat, 340);
        Add(MessageKind.Chat, 800);
        Assert.Equal(500, Tab().Count);
        Assert.Empty(Tab(FeedGroup.Gift));
        Assert.Empty(Tab(FeedGroup.SuperChat));
        List<ChatLine> paid = Tab(custom);
        Assert.Equal(500, paid.Count);
        Assert.Equal("81", paid[0].Id);
        Assert.Equal(500, _timeline.ReadActivity().ExtraHistory);
        Assert.Equal(500, _feed.Unread(custom));
        _feed.MarkRead(custom);
        Assert.All(Tab(custom), row => Assert.True(row.IsMarkedRead));

        _settings.ChatLayout = _settings.ChatLayout.DeleteGroup(custom);
        Apply();
        Assert.Empty(Tab(FeedGroup.Gift));
        Assert.Equal(0, _timeline.ReadActivity().ExtraHistory);
    }

    [Fact]
    public void AShortBurstStillReachesTheScreenAfterOtherCategoriesFillTheirReservations()
    {
        foreach (LiveEventKind kind in new[] { LiveEventKind.Gift, LiveEventKind.SuperChat, LiveEventKind.Guard,
            LiveEventKind.Follow, LiveEventKind.Enter, LiveEventKind.LotteryStart, LiveEventKind.Warning })
        {
            for (int i = 0; i < 50; i++)
            {
                _timeline.Accept(new LiveMessage(MessageKind.Interaction, "观众", "消息", DateTimeOffset.UnixEpoch)
                {
                    Event = kind
                });
            }
        }
        Add(MessageKind.Chat, 500);
        Tab();
        long before = _feed.Counters.Read().Displayed;
        Add(MessageKind.Chat, 80);
        Add(MessageKind.Gift);
        Add(MessageKind.Chat, 79);
        Assert.Equal(500, Tab().Count);
        Assert.Equal(160, _feed.Counters.Read().Displayed - before);
        Assert.Equal(0, _feed.Counters.Read().Pending);
    }
}
