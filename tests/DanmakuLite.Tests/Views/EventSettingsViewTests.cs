using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using DanmakuLite.Bilibili.Messages;
using DanmakuLite.Models;
using DanmakuLite.Models.Settings;
using DanmakuLite.Views;

namespace DanmakuLite.Tests.Views;

[Collection(nameof(WpfCollection))]
public sealed class EventSettingsViewTests(WpfTestHost host)
{
    private static IEnumerable<EventSettingRow> EventRows(EventSettingsView panel) =>
        panel.EventSections.Children.Cast<StackPanel>().SelectMany(group => group.Children.Cast<EventSettingRow>());

    private static IEnumerable<CheckBox> EventOptions(EventSettingsView panel) =>
        EventRows(panel).Select(row => row.VisibilityToggle);

    private static void Select(RadioButton option)
    {
        option.IsChecked = true;
        option.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
    }

    private static void Toggle(CheckBox option)
    {
        option.IsChecked = !option.IsChecked;
        option.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
    }

    [Fact]
    public Task OnlyCaptainsIsAnOptionalFilterUnderGuardEntriesAndResetsWithSubscriptions() => host.RunAsync(() =>
    {
        AppSettings settings = new();
        SettingsView view = new();
        view.Open(settings, null, true);
        EventSettingsView events = view.EventsPanel;
        EventSettingRow guard = EventRows(events).Single(row => row.Kind == LiveEventKind.GuardEntry);
        Assert.Equal(Visibility.Collapsed, events.CaptainOnly.Visibility);
        Toggle(guard.VisibilityToggle);
        Assert.Equal(Visibility.Visible, events.CaptainOnly.Visibility);
        Assert.False(events.CaptainOnly.IsChecked);
        Toggle(events.CaptainOnly);
        Assert.True(settings.CaptainEntriesOnly);
        Assert.False(settings.IsEventVisible(LiveEventKind.EntryEffect));
        Assert.False(settings.IsEventVisible(LiveEventKind.Enter));
        Select(view.PresetPanel.Streamer);
        Assert.False(settings.CaptainEntriesOnly);
        Toggle(events.CaptainOnly);
        Assert.True(events.ResetEvents.IsEnabled);
        events.ResetEvents.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Assert.False(settings.CaptainEntriesOnly);
        Select(view.PresetPanel.Viewer);
        Assert.True(events.CaptainOnly.IsChecked);
        view.PresetPanel.Reset.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Assert.False(settings.CaptainEntriesOnly);
        Assert.Equal(Visibility.Collapsed, events.CaptainOnly.Visibility);
    });

    [Fact]
    public Task EveryEventHasOneSwitchAndOnlyItsOwnSettingChanges() => host.RunAsync(() =>
    {
        SettingsView view = new();
        AppSettings settings = new();
        int changes = 0;
        view.Changed += () => changes++;
        view.Open(settings, null, true);
        EventSettingsView panel = view.EventsPanel;
        Assert.True(view.MaintainPresence.IsChecked);
        Assert.Equal(Visibility.Collapsed, panel.EventDisplayOptions.Visibility);
        Assert.Equal(Visibility.Collapsed, panel.StatisticsOptions.Visibility);
        CheckBox[] stats = panel.StatisticsGrid.Children.Cast<CheckBox>().ToArray();
        Assert.NotEmpty(stats);
        Assert.All(stats, box => Assert.False(box.IsChecked));
        Dictionary<LiveEventKind, CheckBox> options = EventOptions(panel).Concat(stats).ToDictionary(box =>
            (LiveEventKind)box.Tag);
        Assert.Equal(Enum.GetValues<LiveEventKind>().Where(kind =>
            kind != LiveEventKind.RoomChange), options.Keys.Order());
        Assert.Equal(0, changes);
        foreach ((LiveEventKind kind, CheckBox? box) in options)
        {
            Assert.Equal(LiveEventOptions.Label(kind), box.Content);
            Assert.Equal(LiveEventOptions.DefaultVisible(kind), box.IsChecked);
            Toggle(box);
            Assert.Equal(!LiveEventOptions.DefaultVisible(kind), settings.IsEventVisible(kind));
            Assert.Single(settings.EventVisibility);
            Toggle(box);
            Assert.False(panel.ResetEvents.IsEnabled);
            Assert.Empty(settings.EventVisibility);
        }
        Assert.Equal(options.Count * 2, changes);
        Assert.True(settings.MaintainPresence);
    });

    [Fact]
    public Task StreamerEnablesAllMessageRowsAndStatisticsWithQuietNotices() => host.RunAsync(() =>
    {
        SettingsView view = new();
        view.Open(new AppSettings(), null, true);
        Select(view.PresetPanel.Streamer);
        EventSettingRow[] rows = EventRows(view.EventsPanel).ToArray();
        Assert.All(rows, row => Assert.True(row.VisibilityToggle.IsChecked));
        Assert.All(view.EventsPanel.StatisticsGrid.Children.Cast<CheckBox>(), box => Assert.True(box.IsChecked));
        Assert.Equal("已开启 7 / 7 项", view.EventsPanel.StatisticsToggle.Tag);
        Assert.Equal([LiveEventKind.Mirror, LiveEventKind.Recall, LiveEventKind.Mvp, LiveEventKind.Battle,
            LiveEventKind.Notice, LiveEventKind.Effect, LiveEventKind.Activity],
            rows.Where(row => row.Silent.IsChecked == true).Select(row => row.Kind));
    });

    [Fact]
    public Task ShareFollowsModeChangesUntilManuallySetAndResetRestoresModeDefaults() => host.RunAsync(() =>
    {
        SettingsView view = new();
        AppSettings settings = new();
        view.Open(settings, null, true);
        EventSettingsView panel = view.EventsPanel;
        CheckBox share = EventRows(panel).Single(row => row.Kind == LiveEventKind.Share).VisibilityToggle;
        Assert.False(share.IsChecked);
        Assert.Contains("观众模式推荐关闭", (string)share.ToolTip);
        Select(view.PresetPanel.Streamer);
        Assert.True(share.IsChecked);
        Assert.Contains("主播模式推荐开启", (string)share.ToolTip);
        Assert.False(panel.ResetEvents.IsEnabled);
        Toggle(share);
        Assert.Contains("已手动设置", (string)share.ToolTip);
        Select(view.PresetPanel.Viewer);
        Assert.False(share.IsChecked);
        Assert.False(panel.ResetEvents.IsEnabled);
        Toggle(share);
        Select(view.PresetPanel.Streamer);
        Assert.False(share.IsChecked);
        Assert.True(panel.ResetEvents.IsEnabled);
        view.PresetPanel.Reset.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Assert.True(share.IsChecked);
        Assert.DoesNotContain("已手动设置", (string)share.ToolTip);
        Assert.False(panel.ResetEvents.IsEnabled);
        Assert.False(settings.MaintainPresence);
        Select(view.PresetPanel.Viewer);
        Assert.True(share.IsChecked);
        Assert.True(panel.ResetEvents.IsEnabled);
        panel.ResetEvents.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Assert.False(share.IsChecked);
        Assert.True(settings.MaintainPresence);
    });

    [Fact]
    public Task EveryMessageModeIsIndependentAndSurvivesHidingItsEvent() => host.RunAsync(() =>
    {
        SettingsView view = new();
        AppSettings settings = new();
        view.Open(settings, null, true);
        EventSettingRow[] rows = EventRows(view.EventsPanel).ToArray();
        Assert.Equal(Enum.GetValues<LiveEventKind>().Where(LiveEventOptions.HasReadMode), rows.Select(row =>
            row.Kind).Order());
        Assert.Equal(7, view.EventsPanel.StatisticsGrid.Children.Count);
        foreach (EventSettingRow row in rows)
        {
            CheckBox toggle = row.VisibilityToggle;
            bool initiallyVisible = toggle.IsChecked == true;
            if (!initiallyVisible)
            {
                Toggle(toggle);
            }

            Assert.Equal(Visibility.Visible, row.ModeChoices.Visibility);
            Assert.True(row.Silent.IsChecked);
            Assert.Equal(Visibility.Hidden, row.FollowPreset.Visibility);
            Select(row.OnDisplay);
            Assert.Equal(ReadMode.OnDisplay, settings.GetReadMode(row.Kind));
            Select(row.Manual);
            Assert.Equal(ReadMode.Manual, settings.GetReadMode(row.Kind));
            Assert.Equal(Visibility.Visible, row.FollowPreset.Visibility);
            Assert.Single(settings.EventReadModes);
            Toggle(toggle);
            Assert.Equal(Visibility.Collapsed, row.ModeChoices.Visibility);
            Toggle(toggle);
            Assert.True(row.Manual.IsChecked);
            Assert.Equal(ReadMode.Manual, settings.GetReadMode(row.Kind));
            row.FollowPreset.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Assert.True(row.Silent.IsChecked);
            Assert.Empty(settings.EventReadModes);
            if (!initiallyVisible)
            {
                Toggle(toggle);
            }
        }
        Assert.Empty(settings.EventVisibility);
    });

    [Fact]
    public Task GuardChatAndEntryCanBeConfiguredSeparatelyFromOtherMessages() => host.RunAsync(() =>
    {
        SettingsView view = new();
        AppSettings settings = new();
        view.Open(settings, null, true);
        Dictionary<LiveEventKind, EventSettingRow> rows = EventRows(view.EventsPanel).ToDictionary(row => row.Kind);
        Assert.Equal(["普通文字弹幕", "普通表情包弹幕", "大航海文字弹幕", "大航海表情包弹幕"],
            EventOptions(view.EventsPanel).Take(4).Select(box => (string)box.Content));
        EventSettingRow chat = rows[LiveEventKind.Chat];
        EventSettingRow emote = rows[LiveEventKind.EmoticonChat];
        EventSettingRow guardChat = rows[LiveEventKind.GuardChat];
        EventSettingRow guardEmote = rows[LiveEventKind.GuardEmoticonChat];
        EventSettingRow entry = rows[LiveEventKind.Enter];
        EventSettingRow effect = rows[LiveEventKind.EntryEffect];
        EventSettingRow guardEntry = rows[LiveEventKind.GuardEntry];
        Assert.Equal("大航海进场", guardEntry.VisibilityToggle.Content);
        Assert.All(new[] { chat, emote, guardChat, guardEmote }, row =>
        {
            Assert.True(row.VisibilityToggle.IsChecked);
            Assert.True(row.Silent.IsChecked);
        });
        Assert.False(guardEntry.VisibilityToggle.IsChecked);
        Select(view.PresetPanel.Streamer);
        Assert.True(chat.OnDisplay.IsChecked);
        Assert.True(emote.OnDisplay.IsChecked);
        Assert.True(entry.OnDisplay.IsChecked);
        Assert.True(effect.OnDisplay.IsChecked);
        Assert.True(guardChat.OnDisplay.IsChecked);
        Assert.True(guardEmote.OnDisplay.IsChecked);
        Assert.True(guardEntry.Manual.IsChecked);
        Select(guardChat.Manual);
        Assert.True(guardEmote.OnDisplay.IsChecked);
        Toggle(chat.VisibilityToggle);
        Toggle(guardEmote.VisibilityToggle);
        Toggle(entry.VisibilityToggle);
        Toggle(effect.VisibilityToggle);
        Assert.True(emote.VisibilityToggle.IsChecked);
        Assert.True(guardChat.VisibilityToggle.IsChecked);
        Assert.True(guardEntry.VisibilityToggle.IsChecked);
        Select(guardEntry.Silent);
        Assert.True(guardChat.Manual.IsChecked);
        Assert.True(entry.OnDisplay.IsChecked);
        Assert.True(effect.OnDisplay.IsChecked);
        Select(view.PresetPanel.Viewer);
        Assert.True(chat.VisibilityToggle.IsChecked);
        Assert.True(guardEmote.VisibilityToggle.IsChecked);
        Assert.True(guardChat.Silent.IsChecked);
        Assert.False(guardEntry.VisibilityToggle.IsChecked);
        Select(view.PresetPanel.Streamer);
        Assert.False(chat.VisibilityToggle.IsChecked);
        Assert.False(guardEmote.VisibilityToggle.IsChecked);
        Assert.True(guardEntry.Silent.IsChecked);
        Assert.True(guardChat.Manual.IsChecked);
        guardChat.FollowPreset.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Assert.True(guardChat.OnDisplay.IsChecked);
        Assert.True(guardEntry.Silent.IsChecked);
    });

    [Fact]
    public Task ExplicitChoicesRemainScopedToTheModeWhenReopeningOrResettingVisibility() => host.RunAsync(() =>
    {
        SettingsView view = new();
        AppSettings settings = new();
        view.Open(settings, null, true);
        EventSettingsView panel = view.EventsPanel;
        EventSettingRow gift = EventRows(panel).Single(row => row.Kind == LiveEventKind.Gift);
        EventSettingRow sc = EventRows(panel).Single(row => row.Kind == LiveEventKind.SuperChat);
        int changes = 0;
        view.Changed += () => changes++;
        Select(gift.OnDisplay);
        Assert.Contains("观众模式的「静默」", (string)gift.FollowPreset.ToolTip);
        Select(view.PresetPanel.Streamer);
        Assert.Contains("主播模式的「手动」", (string)gift.FollowPreset.ToolTip);
        Assert.True(gift.Manual.IsChecked);
        Assert.Equal(Visibility.Hidden, gift.FollowPreset.Visibility);
        Assert.True(sc.Manual.IsChecked);
        Select(gift.Silent);
        Toggle(gift.VisibilityToggle);
        panel.ResetEvents.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        view.Open(new AppSettings(), null, true);
        Assert.Equal(Visibility.Hidden, gift.FollowPreset.Visibility);
        view.Open(settings, null, true);
        Assert.True(gift.VisibilityToggle.IsChecked);
        Assert.True(gift.Silent.IsChecked);
        Assert.Equal(Visibility.Visible, gift.FollowPreset.Visibility);
        gift.FollowPreset.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Assert.True(gift.Manual.IsChecked);
        Assert.Equal(Visibility.Hidden, gift.FollowPreset.Visibility);
        Select(view.PresetPanel.Viewer);
        Assert.True(sc.Silent.IsChecked);
        Assert.True(gift.OnDisplay.IsChecked);
        Assert.Equal(7, changes);
    });

    [Fact]
    public Task ReadModesAreExclusiveAndDoNotEnableHiddenEventsOrAccountPresence() => host.RunAsync(() =>
    {
        SettingsView view = new();
        AppSettings settings = new()
        { MaintainPresence = false };
        int changes = 0;
        view.Changed += () => changes++;
        view.Open(settings, null, true);
        EventSettingRow chat = EventRows(view.EventsPanel).Single(row => row.Kind == LiveEventKind.Chat);
        Assert.True(chat.Silent.IsChecked);
        (RadioButton Option, ReadMode Mode)[] modes =
        [
            (chat.Silent, ReadMode.Silent),
            (chat.Manual, ReadMode.Manual),
            (chat.OnDisplay, ReadMode.OnDisplay)
        ];
        int expectedChanges = 0;
        foreach ((RadioButton? option, ReadMode mode) in modes)
        {
            Select(option);
            Assert.Equal(mode, settings.GetReadMode(LiveEventKind.Chat));
            Assert.Equal(++expectedChanges, changes);
            Assert.False(settings.MaintainPresence);
            Assert.False(settings.IsEventVisible(LiveEventKind.Enter));
            Assert.False(settings.IsEventVisible(LiveEventKind.EntryEffect));
            Assert.Empty(settings.EventVisibility);

            view.Open(new AppSettings(), null, true);
            view.Open(settings, null, true);
            Assert.Same(option, Assert.Single(modes, item => item.Option.IsChecked == true).Option);
            Assert.Equal(Visibility.Visible, chat.FollowPreset.Visibility);
            Assert.Equal(expectedChanges, changes);
        }
    });

    [Fact]
    public Task OnlineStatisticsAndAccountPresenceHaveIndependentStatuses() => host.RunAsync(() =>
    {
        SettingsView view = new();
        AppSettings settings = new()
        { MaintainPresence = false };
        view.Open(settings, null, true);
        EventSettingsView panel = view.EventsPanel;
        CheckBox online = panel.StatisticsGrid.Children.Cast<CheckBox>().Single(box =>
            (LiveEventKind)box.Tag == LiveEventKind.Online);
        int changes = 0;
        view.Changed += () => changes++;
        Assert.Equal(Visibility.Collapsed, view.PresenceDetails.Visibility);
        Assert.Equal("关闭", panel.StatisticsToggle.Tag);
        Toggle(online);
        Assert.Equal($"已开启 1 / {panel.StatisticsGrid.Children.Count} 项", panel.StatisticsToggle.Tag);
        Assert.False(settings.MaintainPresence);
        Assert.Equal(Visibility.Collapsed, view.PresenceDetails.Visibility);
        Toggle(view.MaintainPresence);
        Assert.Equal(Visibility.Visible, view.PresenceDetails.Visibility);
        view.ShowPresence("已进入当前直播间");
        Assert.Equal("已进入当前直播间", view.PresenceStatus.Text);
        Assert.Equal(2, changes);
        Toggle(view.MaintainPresence);
        Assert.Equal(Visibility.Collapsed, view.PresenceDetails.Visibility);
        Assert.True(settings.IsEventVisible(LiveEventKind.Online));
        Assert.Equal(3, changes);
    });

    [Fact]
    public Task RestoreAffectsAllEventGroupsAndStatisticsButKeepsPresenceAndMessageDetails() => host.RunAsync(() =>
    {
        SettingsView view = new();
        AppSettings settings = new()
        { ShowNickname = false };
        settings.SetReadMode(LiveEventKind.Gift, ReadMode.Manual);
        view.Open(settings, null, true);
        EventSettingsView panel = view.EventsPanel;
        Toggle(view.MaintainPresence);
        Assert.False(settings.MaintainPresence);
        Assert.Empty(settings.EventVisibility);
        Toggle(EventOptions(panel).First());
        Toggle(panel.StatisticsGrid.Children.Cast<CheckBox>().First());
        Assert.Equal(2, settings.EventVisibility.Count);
        view.Open(new AppSettings(), null, true);
        Assert.True(view.MaintainPresence.IsChecked);
        Assert.False(panel.ResetEvents.IsEnabled);
        view.Open(settings, null, true);
        Assert.False(view.MaintainPresence.IsChecked);
        Assert.True(panel.ResetEvents.IsEnabled);
        int changes = 0;
        view.Changed += () => changes++;
        panel.ResetEvents.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Assert.Equal(1, changes);
        Assert.Empty(settings.EventVisibility);
        Assert.False(settings.ShowNickname);
        Assert.False(settings.MaintainPresence);
        Assert.Equal(ReadMode.Manual, settings.GetReadMode(LiveEventKind.Gift));
        Assert.True(EventRows(panel).Single(row => row.Kind == LiveEventKind.Gift).Manual.IsChecked);
        Assert.False(panel.ResetEvents.IsEnabled);
        Assert.All(panel.StatisticsGrid.Children.Cast<CheckBox>(), box => Assert.False(box.IsChecked));
    });

    [Theory]
    [InlineData(334)]
    [InlineData(240)]
    public Task CategoriesKeepSwitchesInsideTheSettingsViewport(int width) => host.RunAsync(() =>
    {
        SettingsView view = new()
        { FontSize = 13 };
        AppSettings settings = new();
        foreach (LiveEventKind kind in Enum.GetValues<LiveEventKind>())
        {
            settings.SetEventVisible(kind, true);
            settings.SetReadMode(kind, ReadMode.Silent);
        }
        view.Open(settings, null, true);
        EventSettingsView panel = view.EventsPanel;
        panel.EventDisplayToggle.IsChecked = panel.StatisticsToggle.IsChecked = true;
        view.Measure(new Size(width, 518));
        view.Arrange(new Rect(0, 0, width, 518));
        view.UpdateLayout();
        Assert.Equal(Visibility.Visible, panel.EventDisplayOptions.Visibility);
        Assert.Equal(Visibility.Visible, panel.StatisticsOptions.Visibility);
        Assert.True(panel.EventDisplayToggle.ActualHeight > 0);
        foreach (RadioButton group in panel.EventGroups.Children.Cast<RadioButton>())
        {
            group.IsChecked = true;
            view.UpdateLayout();
            StackPanel visible = Assert.Single(panel.EventSections.Children.Cast<StackPanel>(),
                grid => grid.Visibility == Visibility.Visible);
            EventSettingRow[] rows = visible.Children.Cast<EventSettingRow>().ToArray();
            foreach (EventSettingRow row in rows)
            {
                Assert.Equal(group.Content, LiveEventOptions.Group(row.Kind));
                Assert.Equal(width == 240 ? 1 : 0, Grid.GetRow(row.ModeChoices));
                foreach (ButtonBase button in new ButtonBase[]
                {
                    row.Silent,
                    row.OnDisplay,
                    row.Manual,
                    row.FollowPreset
                })
                {
                    TextBlock label = new()
                    { Text = (string)button.Content, FontSize = button.FontSize, FontFamily = button.FontFamily };
                    label.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                    Assert.True(label.DesiredSize.Width <= button.ActualWidth);
                    Assert.True(button.TranslatePoint(new Point(button.ActualWidth, 0), view).X <= width);
                }
            }
            foreach (CheckBox? box in rows.Select(row => row.VisibilityToggle)
                .Concat(panel.StatisticsGrid.Children.Cast<CheckBox>()))
            {
                Assert.True(box.ActualHeight > 0);
                TextBlock label = new()
                { Text = (string)box.Content, FontSize = box.FontSize, FontFamily = box.FontFamily };
                label.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                Assert.True(label.DesiredSize.Width + 34 <= box.ActualWidth);
                Assert.True(box.TranslatePoint(new Point(box.ActualWidth, 0), view).X <= width);
            }
        }
    });
}
