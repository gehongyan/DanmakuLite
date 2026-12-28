using System.Text.Json;
using DanmakuLite.Bilibili.Messages;
using DanmakuLite.Models;
using DanmakuLite.Models.Layout;
using DanmakuLite.Models.Settings;

namespace DanmakuLite.Tests.Models;

public class AppSettingsTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void AnimationModeDefaultsToAutoAndRemainsSharedAcrossPresetSwitchesAndResets(int value)
    {
        AppSettings settings = Assert.IsType<AppSettings>(JsonSerializer.Deserialize<AppSettings>("{}"));
        Assert.Equal(AnimationMode.Automatic, settings.AnimationMode);
        AnimationMode mode = (AnimationMode)value;
        settings.AnimationMode = mode;
        settings.SwitchPreset("主播");
        settings.ResetPreset();
        Assert.Equal(mode, settings.AnimationMode);

        string json = JsonSerializer.Serialize(settings);
        AppSettings restored = Assert.IsType<AppSettings>(JsonSerializer.Deserialize<AppSettings>(json));
        restored.SwitchPreset("观众");
        restored.ResetPreset();
        Assert.Equal(mode, restored.AnimationMode);
        restored.SwitchPreset("主播");
        Assert.Equal(mode, restored.AnimationMode);
    }

    [Fact]
    public void EveryLiveEventHasAConsistentLabelFeedAndReadPolicy()
    {
        foreach (LiveEventKind kind in Enum.GetValues<LiveEventKind>())
        {
            Assert.False(string.IsNullOrWhiteSpace(LiveEventOptions.Label(kind)));
            Assert.False(string.IsNullOrWhiteSpace(LiveEventOptions.Group(kind)));
            bool inFeed = LiveEventOptions.Feed(kind) != FeedGroup.None;
            Assert.Equal(LiveEventOptions.HasReadMode(kind), inFeed);
            if (!inFeed)
            {
                Assert.Equal(ReadMode.Silent, LiveEventOptions.DefaultReadMode(kind, DisplayPreset.Streamer));
            }
        }
    }

    [Fact]
    public void ExistingSettingsUseSilentViewerDefaultsAndKeepOnlyExplicitChoices()
    {
        AppSettings? settings = JsonSerializer.Deserialize<AppSettings>("""{"EventVisibility":{"Enter":true}}""");
        Assert.NotNull(settings);
        Assert.Empty(settings.EventReadModes);
        Assert.All(Enum.GetValues<LiveEventKind>(), kind => Assert.Equal(ReadMode.Silent, settings.GetReadMode(kind)));
        foreach (ReadMode mode in Enum.GetValues<ReadMode>())
        {
            settings.SetReadMode(LiveEventKind.Enter, mode);
            AppSettings? restored = JsonSerializer.Deserialize<AppSettings>(JsonSerializer.Serialize(settings));
            Assert.NotNull(restored);
            Assert.Equal(mode, Assert.Single(restored.EventReadModes).Value);
            Assert.Equal(mode, restored.GetReadMode(LiveEventKind.Enter));
            Assert.True(restored.IsEventVisible(LiveEventKind.Enter));
            Assert.False(restored.IsEventVisible(LiveEventKind.EntryEffect));
        }
    }

    [Fact]
    public void StreamerUsesManualReadingForSupportAndGuardsAndKeepsBackgroundEventsSilent()
    {
        AppSettings settings = new();
        settings.SwitchPreset("主播");
        LiveEventKind[] events = Enum.GetValues<LiveEventKind>();
        LiveEventKind[] manual = [
                LiveEventKind.Gift, LiveEventKind.SuperChat, LiveEventKind.Guard,
            LiveEventKind.GuardRenew,
            LiveEventKind.GuardChat,
            LiveEventKind.GuardEmoticonChat,
            LiveEventKind.GuardEntry
            ];
        LiveEventKind[] silent = [LiveEventKind.Mirror, LiveEventKind.Recall, LiveEventKind.Mvp, LiveEventKind.Battle,
            LiveEventKind.Notice, LiveEventKind.Effect, LiveEventKind.Activity];
        Assert.All(manual, kind => Assert.Equal(ReadMode.Manual, settings.GetReadMode(kind)));
        Assert.All(silent, kind => Assert.Equal(ReadMode.Silent, settings.GetReadMode(kind)));
        Assert.All(events.Except(manual).Except(silent).Where(LiveEventOptions.HasReadMode),
            kind => Assert.Equal(ReadMode.OnDisplay, settings.GetReadMode(kind)));
        foreach (LiveEventKind kind in events.Where(kind => !LiveEventOptions.HasReadMode(kind)))
        {
            settings.SetReadMode(kind, ReadMode.Manual);
            Assert.Equal(ReadMode.Silent, settings.GetReadMode(kind));
        }
        settings.SwitchPreset("观众");
        Assert.All(events, kind => Assert.Equal(ReadMode.Silent, settings.GetReadMode(kind)));
        Assert.Empty(settings.EventReadModes);
    }

    [Fact]
    public void OnlyVisibleEventsThatCanBeUnreadEnableTheFilter()
    {
        AppSettings settings = new()
        { OnlyUnread = true };
        Assert.False(settings.CanFilterUnread);
        settings.SetEventVisible(LiveEventKind.Online, true);
        settings.SetReadMode(LiveEventKind.Like, ReadMode.Manual);
        Assert.False(settings.CanFilterUnread);
        settings.SetEventVisible(LiveEventKind.Like, true);
        Assert.True(settings.CanFilterUnread);
        settings.SetReadMode(LiveEventKind.Like, null);
        Assert.False(settings.CanFilterUnread);
        settings.SetReadMode(LiveEventKind.Chat, ReadMode.OnDisplay);
        Assert.True(settings.CanFilterUnread);
        settings.SwitchPreset("主播");
        Assert.False(settings.OnlyUnread);
        Assert.True(settings.CanFilterUnread);
        foreach (LiveEventKind kind in Enum.GetValues<LiveEventKind>())
        {
            settings.SetEventVisible(kind, LiveEventOptions.IsStatistic(kind));
        }

        Assert.False(settings.CanFilterUnread);
        settings.SwitchPreset("观众");
        Assert.True(settings.CanFilterUnread);
        Assert.True(settings.OnlyUnread);
        Assert.False(JsonSerializer.SerializeToElement(settings)
            .TryGetProperty(nameof(AppSettings.CanFilterUnread), out _));
    }

    [Fact]
    public void ExplicitModesKeepTheirValueUntilRestoredToTheActiveMode()
    {
        AppSettings settings = new();
        settings.SetReadMode(LiveEventKind.Chat, ReadMode.OnDisplay);
        settings.SetReadMode(LiveEventKind.Like, ReadMode.Manual);
        settings.SetReadMode(LiveEventKind.LikeCount, ReadMode.Manual);
        settings.SetReadMode(LiveEventKind.RoomChange, ReadMode.Manual);
        settings.SetEventVisible(LiveEventKind.RoomChange, true);
        Assert.False(settings.IsEventVisible(LiveEventKind.RoomChange));
        Assert.Empty(settings.EventVisibility);
        Assert.Equal(2, settings.EventReadModes.Count);
        Assert.Equal(ReadMode.OnDisplay, settings.GetReadMode(LiveEventKind.Chat));
        Assert.Equal(ReadMode.Manual, settings.GetReadMode(LiveEventKind.Like));
        Assert.False(settings.IsEventVisible(LiveEventKind.Like));
        Assert.Equal(ReadMode.Silent, settings.GetReadMode(LiveEventKind.LikeCount));
        settings.SetReadMode(LiveEventKind.Chat, null);
        Assert.Equal(ReadMode.Silent, settings.GetReadMode(LiveEventKind.Chat));
        Assert.Single(settings.EventReadModes);
    }

    [Fact]
    public void ViewerAndStreamerRecommendDifferentInteractions()
    {
        AppSettings settings = new();
        Assert.Equal("观众", settings.CurrentPreset);
        Assert.Equal(1, settings.ChatLayout.Columns);
        Assert.True(settings.ShowComposer);
        Assert.False(settings.ShowMessagePins);
        Assert.False(settings.OnlyUnread || settings.KeepImportantUnread);
        Assert.False(settings.IsEventVisible(LiveEventKind.Follow));
        Assert.Equal(ReadMode.Silent, settings.GetReadMode(LiveEventKind.Follow));
        LiveEventKind[] common =
        [
            LiveEventKind.Chat, LiveEventKind.EmoticonChat, LiveEventKind.GuardChat, LiveEventKind.GuardEmoticonChat,
            LiveEventKind.Gift, LiveEventKind.SuperChat,
            LiveEventKind.SuperChatRecall, LiveEventKind.Guard, LiveEventKind.GuardRenew,
            LiveEventKind.LotteryStart, LiveEventKind.LotteryAward, LiveEventKind.RedPacketStart,
            LiveEventKind.RedPacketAward, LiveEventKind.LiveStart, LiveEventKind.LiveEnd, LiveEventKind.Warning,
            LiveEventKind.CutOff, LiveEventKind.SilentOn, LiveEventKind.SilentOff, LiveEventKind.Block
        ];
        LiveEventKind[] kinds = Enum.GetValues<LiveEventKind>();
        Assert.Equal(common.Order(), kinds.Where(settings.IsEventVisible));

        settings.SwitchPreset("主播");
        Assert.Equal("主播", settings.CurrentPreset);
        Assert.Equal((336d, 448d, 2), (settings.Width, settings.Height, settings.ChatLayout.Columns));
        Assert.True(settings.ShowComposer);
        Assert.False(settings.OnlyUnread);
        Assert.True(settings.ShowMessagePins);
        Assert.False(settings.KeepImportantUnread);
        Assert.Equal(ReadMode.OnDisplay, settings.GetReadMode(LiveEventKind.Follow));
        Assert.Equal(kinds.Where(LiveEventOptions.IsConfigurable), kinds.Where(settings.IsEventVisible));
        settings.SwitchPreset("观众");
        Assert.Equal(336, settings.Width);
        Assert.False(settings.ShowMessagePins);
        Assert.Equal(common.Order(), kinds.Where(settings.IsEventVisible));
        Assert.Empty(settings.EventVisibility);
    }

    [Theory]
    [InlineData(LiveEventKind.Follow)]
    [InlineData(LiveEventKind.Share)]
    [InlineData(LiveEventKind.Enter)]
    [InlineData(LiveEventKind.EntryEffect)]
    [InlineData(LiveEventKind.GuardEntry)]
    [InlineData(LiveEventKind.Like)]
    [InlineData(LiveEventKind.AdminAdd)]
    [InlineData(LiveEventKind.AdminRemove)]
    [InlineData(LiveEventKind.AdminList)]
    [InlineData(LiveEventKind.Mirror)]
    [InlineData(LiveEventKind.Recall)]
    [InlineData(LiveEventKind.Mvp)]
    [InlineData(LiveEventKind.Battle)]
    [InlineData(LiveEventKind.Notice)]
    [InlineData(LiveEventKind.Effect)]
    [InlineData(LiveEventKind.Activity)]
    public void EventOverridesBelongToTheSelectedMode(LiveEventKind kind)
    {
        AppSettings settings = new();
        settings.SetEventVisible(kind, true);
        settings.SwitchPreset("主播");
        Assert.Empty(settings.EventVisibility);
        settings.SetEventVisible(kind, false);
        AppSettings? restored = JsonSerializer.Deserialize<AppSettings>(JsonSerializer.Serialize(settings));
        Assert.NotNull(restored);
        Assert.False(restored.IsEventVisible(kind));
        restored.ResetEventVisibility();
        Assert.True(restored.IsEventVisible(kind));
        restored.SwitchPreset("观众");
        Assert.True(restored.IsEventVisible(kind));
        restored.ResetPreset();
        Assert.False(restored.IsEventVisible(kind));
        Assert.Empty(restored.EventVisibility);
    }

    [Fact]
    public void PresenceFollowsTheSelectedModeAndIsUnaffectedByResettingSubscriptionsAlone()
    {
        AppSettings settings = new();
        Assert.True(settings.MaintainPresence);
        settings.MaintainPresence = false;
        settings.SwitchPreset("主播");
        Assert.False(settings.MaintainPresence);
        settings.MaintainPresence = true;
        settings.ResetEventVisibility();
        Assert.True(settings.MaintainPresence);

        AppSettings? restored = JsonSerializer.Deserialize<AppSettings>(JsonSerializer.Serialize(settings));
        Assert.NotNull(restored);
        Assert.True(restored.MaintainPresence);
        restored.SwitchPreset("观众");
        restored.ResetEventVisibility();
        Assert.False(restored.MaintainPresence);
        restored.ResetPreset();
        Assert.True(restored.MaintainPresence);
        restored.SwitchPreset("主播");
        Assert.True(restored.MaintainPresence);
        restored.ResetPreset();
        Assert.False(restored.MaintainPresence);
    }

    [Fact]
    public void ModeResetRestoresMessagePinsAndUnreadRetentionWithoutChangingWindowPinning()
    {
        AppSettings settings = new()
        { OnTop = false, KeepImportantUnread = true, ShowMessagePins = true };
        settings.SwitchPreset("主播");
        Assert.True(settings.ShowMessagePins);
        settings.ShowMessagePins = false;
        settings.SwitchPreset("观众");
        Assert.True(settings.ShowMessagePins);
        Assert.True(settings.KeepImportantUnread);
        settings.ResetPreset();
        Assert.False(settings.ShowMessagePins);
        Assert.False(settings.KeepImportantUnread);
        settings.SwitchPreset("主播");
        Assert.False(settings.ShowMessagePins);
        settings.ResetPreset();
        Assert.True(settings.ShowMessagePins);
        Assert.False(settings.OnTop);
        Assert.False(settings.KeepImportantUnread);
    }

    [Fact]
    public void EventVisibilityStatisticsAndUnreadSettingsResetOnlyInTheActiveMode()
    {
        AppSettings settings = new();
        settings.SetEventVisible(LiveEventKind.Online, true);
        settings.SetReadMode(LiveEventKind.Follow, ReadMode.OnDisplay);
        settings.SwitchPreset("主播");
        settings.SetEventVisible(LiveEventKind.Enter, false);
        settings.SetEventVisible(LiveEventKind.Chat, false);
        settings.SetEventVisible(LiveEventKind.LikeCount, false);
        settings.SetReadMode(LiveEventKind.Follow, ReadMode.Manual);
        settings.SetReadMode(LiveEventKind.SuperChat, ReadMode.Silent);
        settings.OnlyUnread = settings.KeepImportantUnread = true;
        settings.SwitchPreset("观众");
        Assert.False(settings.OnlyUnread || settings.KeepImportantUnread);
        Assert.True(settings.IsEventVisible(LiveEventKind.Online));
        Assert.False(settings.IsEventVisible(LiveEventKind.LikeCount));
        Assert.True(settings.IsEventVisible(LiveEventKind.Chat));
        Assert.Equal(ReadMode.OnDisplay, settings.GetReadMode(LiveEventKind.Follow));
        settings.ResetPreset();
        Assert.Empty(settings.EventReadModes);
        Assert.Empty(settings.EventVisibility);

        settings.SwitchPreset("主播");
        Assert.True(settings.OnlyUnread && settings.KeepImportantUnread);
        Assert.False(settings.IsEventVisible(LiveEventKind.Enter));
        Assert.False(settings.IsEventVisible(LiveEventKind.LikeCount));
        Assert.False(settings.IsEventVisible(LiveEventKind.Chat));
        Assert.Equal(ReadMode.Manual, settings.GetReadMode(LiveEventKind.Follow));
        Assert.Equal(ReadMode.Silent, settings.GetReadMode(LiveEventKind.SuperChat));
        settings.ResetEventVisibility();
        Assert.True(settings.IsEventVisible(LiveEventKind.Enter));
        Assert.True(settings.IsEventVisible(LiveEventKind.LikeCount));
        Assert.Equal(ReadMode.Manual, settings.GetReadMode(LiveEventKind.Follow));
        settings.ResetPreset();
        Assert.False(settings.OnlyUnread || settings.KeepImportantUnread);
        Assert.Empty(settings.EventReadModes);
        Assert.Equal(ReadMode.Manual, settings.GetReadMode(LiveEventKind.SuperChat));
    }

    [Fact]
    public void AppearanceIsSharedWhileMessageDetailsBelongToEachMode()
    {
        AppSettings settings = new();
        settings.Width = 628;
        settings.Height = 381;
        settings.OnTop = false;
        settings.Theme = WindowTheme.FollowSystem;
        settings.HighContrast = true;
        settings.Opacity = 47;
        settings.ForegroundOpacity = 86;
        settings.FontSize = 18;
        settings.ShowTime = true;
        settings.ShowNickname = false;
        settings.ShowWealthLevel = false;
        settings.ShowMedals = false;
        settings.ShowMedalLevel = false;
        settings.ShowGuardIcon = false;
        settings.ShowEmoticons = false;
        settings.ShowGiftIcon = false;
        settings.ShowGiftCount = false;
        settings.ShowGiftPrice = false;
        settings.ShowBlindBox = false;
        settings.ShowSuperChatLabel = false;
        settings.ShowSuperChatPrice = false;

        void AssertWindow()
        {
            Assert.Equal((628d, 381d), (settings.Width, settings.Height));
            Assert.False(settings.OnTop);
            Assert.Equal(WindowTheme.FollowSystem, settings.Theme);
            Assert.True(settings.HighContrast);
            Assert.Equal((47, 86, 18), (settings.Opacity, settings.ForegroundOpacity, settings.FontSize));
        }
        void AssertMessageDefaults()
        {
            Assert.False(settings.ShowTime);
            Assert.True(settings.ShowNickname && settings.ShowWealthLevel && settings.ShowMedals
                && settings.ShowMedalLevel && settings.ShowGuardIcon && settings.ShowEmoticons);
            Assert.True(settings.ShowGiftIcon && settings.ShowGiftCount && settings.ShowGiftPrice
                && settings.ShowBlindBox && settings.ShowSuperChatLabel && settings.ShowSuperChatPrice);
        }

        settings.SwitchPreset("主播");
        AssertWindow();
        AssertMessageDefaults();
        settings.ShowGiftIcon = false;
        settings.SwitchPreset("观众");
        AssertWindow();
        Assert.True(settings.ShowTime);
        Assert.False(settings.ShowNickname || settings.ShowWealthLevel || settings.ShowMedals
            || settings.ShowMedalLevel || settings.ShowGuardIcon || settings.ShowEmoticons);
        Assert.False(settings.ShowGiftIcon || settings.ShowGiftCount || settings.ShowGiftPrice
            || settings.ShowBlindBox || settings.ShowSuperChatLabel || settings.ShowSuperChatPrice);
        settings.ResetPreset();
        AssertWindow();
        AssertMessageDefaults();
        settings.SwitchPreset("主播");
        Assert.False(settings.ShowGiftIcon);
        settings.ResetPreset();
        AssertWindow();
        AssertMessageDefaults();
    }

    [Fact]
    public void ResetRestoresTheActiveLayoutAndKeepsWindowAndAccountSettings()
    {
        AppSettings settings = new()
        {
            ShowComposer = false,
            HotKey = "Ctrl+Alt+H",
            MaintainPresence = true,
            CheckForUpdates = false,
            Owner = 42,
            Stars = [123],
            FfmpegPath = "ffmpeg.exe"
        };
        settings.Visit(123);
        ChatLayout columns = new()
        { Columns = 3 };
        settings.ChatLayout = columns with
        {
            Workspace = WorkspaceLayout.Create(columns, 3).Float(FeedGroup.Gift, 30, 80)
        };
        settings.SwitchPreset("观众");
        Assert.Equal("观众", settings.CurrentPreset);
        Assert.Equal(3, settings.ChatLayout.Columns);
        Assert.False(settings.ShowComposer);

        settings.SwitchPreset("主播");
        Assert.Equal("主播", settings.CurrentPreset);
        Assert.Equal(2, settings.ChatLayout.Columns);
        Assert.Null(settings.ChatLayout.Workspace);
        Assert.True(settings.ShowComposer);
        settings.ShowComposer = false;
        settings.ChatLayout = new ChatLayout { Columns = 1 };
        settings.SwitchPreset("观众");
        Assert.False(settings.ShowComposer);
        Assert.NotNull(settings.ChatLayout.Workspace);
        Assert.Equal(30, Assert.Single(settings.ChatLayout.Workspace.Floating).Left);
        settings.SwitchPreset("主播");
        Assert.False(settings.ShowComposer);
        Assert.Equal(1, settings.ChatLayout.Columns);
        settings.ResetPreset();
        Assert.True(settings.ShowComposer);
        Assert.Equal(2, settings.ChatLayout.Columns);
        settings.SwitchPreset("观众");
        Assert.NotNull(settings.ChatLayout.Workspace);
        Assert.Equal(30, Assert.Single(settings.ChatLayout.Workspace.Floating).Left);
        Assert.False(settings.ShowComposer);
        settings.ResetPreset();
        Assert.True(settings.ShowComposer);
        Assert.Equal(1, settings.ChatLayout.Columns);
        Assert.Null(settings.ChatLayout.Workspace);
        Assert.Equal("Ctrl+Alt+H", settings.HotKey);
        Assert.True(settings.MaintainPresence);
        Assert.False(settings.CheckForUpdates);
        Assert.Equal("ffmpeg.exe", settings.FfmpegPath);
        Assert.Equal(42, settings.Owner);
        Assert.Equal(123, Assert.Single(settings.Stars));
        Assert.Equal(123, Assert.Single(settings.Recent));
    }

    [Fact]
    public void ExplicitFollowModeIsLocalToTheSelectedPreset()
    {
        AppSettings settings = new();
        Assert.Equal(ReadMode.Silent, settings.GetReadMode(LiveEventKind.Follow));
        settings.SetReadMode(LiveEventKind.Follow, ReadMode.Silent);
        settings.SwitchPreset("主播");
        Assert.Equal(ReadMode.OnDisplay, settings.GetReadMode(LiveEventKind.Follow));
        settings.SetReadMode(LiveEventKind.Follow, ReadMode.Manual);
        settings.ResetPreset();
        Assert.Equal(ReadMode.OnDisplay, settings.GetReadMode(LiveEventKind.Follow));
        settings.SwitchPreset("观众");
        Assert.Equal(ReadMode.Silent, Assert.Single(settings.EventReadModes).Value);
        settings.SetReadMode(LiveEventKind.Follow, null);
        Assert.Empty(settings.EventReadModes);
    }

    [Fact]
    public void WealthLevelDefaultsOnAndPersistsIndependentlyOfNicknameAndMedals()
    {
        AppSettings? settings =
            JsonSerializer.Deserialize<AppSettings>("""{"ShowNickname":false,"ShowMedals":false}""");
        Assert.NotNull(settings);
        Assert.True(settings.ShowWealthLevel);
        settings.ShowWealthLevel = false;
        AppSettings? restored = JsonSerializer.Deserialize<AppSettings>(JsonSerializer.Serialize(settings));
        Assert.NotNull(restored);
        Assert.False(restored.ShowWealthLevel);
        Assert.False(restored.ShowNickname);
        Assert.False(restored.ShowMedals);
        restored.SwitchPreset("主播");
        Assert.True(restored.ShowWealthLevel);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(88)]
    public void SigningOutOrChangingAccountClearsOnlyAccountData(long newOwner)
    {
        AppSettings settings = new()
        {
            Owner = 42,
            Stars = [201, 202],
            Recent = [202, 301],
            Opacity = 65,
            FontSize = 17,
            HotKey = "Alt+Shift+M",
            MaintainPresence = false
        };
        settings.SetEventVisible(LiveEventKind.Follow, true);
        settings.SwitchPreset("主播");
        settings.MaintainPresence = true;
        settings.SetEventVisible(LiveEventKind.Follow, false);

        settings.SwitchAccount(newOwner);

        Assert.Equal(newOwner, settings.Owner);
        Assert.Empty(settings.Stars);
        Assert.Empty(settings.Recent);
        Assert.False(settings.MaintainPresence);
        Assert.False(settings.IsEventVisible(LiveEventKind.Follow));
        settings.SwitchPreset("观众");
        Assert.True(settings.MaintainPresence);
        Assert.True(settings.IsEventVisible(LiveEventKind.Follow));
        Assert.Equal(65, settings.Opacity);
        Assert.Equal(17, settings.FontSize);
        Assert.Equal("Alt+Shift+M", settings.HotKey);
    }

    [Fact]
    public void RestoringTheSameAccountPreservesStarsAndVisitOrder()
    {
        AppSettings settings = new()
        { Owner = 42, Stars = [201], Recent = [302, 201] };

        settings.SwitchAccount(42);

        Assert.Equal(201, Assert.Single(settings.Stars));
        Assert.Equal([302L, 201L], settings.Recent);
    }

    [Fact]
    public void RevisitsMoveToTheFrontAndOnlyTheFiftyNewestDistinctRoomsRemain()
    {
        AppSettings settings = new()
        { Stars = [2] };
        for (int room = 1; room <= 50; room++)
        {
            settings.Visit(room);
        }

        settings.Visit(1);
        settings.Visit(51);

        long[] expected = [51, 1, .. Enumerable.Range(3, 48).Reverse().Select(id => (long)id)];
        Assert.Equal(expected, settings.Recent);
        Assert.Equal(2, Assert.Single(settings.Stars));
    }
}
