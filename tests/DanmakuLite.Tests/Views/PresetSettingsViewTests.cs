using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using DanmakuLite.Bilibili.Messages;
using DanmakuLite.Models;
using DanmakuLite.Models.Settings;
using DanmakuLite.Views;

namespace DanmakuLite.Tests.Views;

[Collection(nameof(WpfCollection))]
public sealed class PresetSettingsViewTests(WpfTestHost host)
{
    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

    private static void Toggle(CheckBox box)
    {
        box.IsChecked = !box.IsChecked;
        box.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
    }

    private static void Select(RadioButton choice)
    {
        choice.IsChecked = true;
        choice.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
    }

    private static void Switch(PresetSettingsView panel, string name) =>
        Select(name == "主播" ? panel.Streamer : panel.Viewer);

    private static string Selected(PresetSettingsView panel) =>
        (string)Assert.Single(new[] { panel.Streamer, panel.Viewer }, item => item.IsChecked == true).Content;

    [Fact]
    public Task SwitchingRefreshesAllControlsWithoutChangingGlobalPreferences() => host.RunAsync(() =>
    {
        SettingsView view = new();
        PresetSettingsView panel = view.PresetPanel;
        AppSettings settings = new()
        { HotKey = "Ctrl+F9" };
        int changes = 0;
        int switches = 0;
        panel.Changed += () => switches++;
        view.Changed += () => changes++;
        view.AccountRequested += () => throw new InvalidOperationException();
        view.LanguageChanged += _ => throw new InvalidOperationException();
        view.RegisterKey += _ => throw new InvalidOperationException();
        view.Open(settings, null, true);
        Assert.Equal("观众", Selected(panel));
        Assert.Equal("重置当前模式", panel.Reset.Content);
        Assert.Contains("观众模式", (string)panel.Reset.ToolTip);
        Assert.Empty(settings.EventReadModes);
        Assert.Equal(ReadMode.Silent, settings.GetReadMode(LiveEventKind.Gift));
        Assert.Equal(0, changes);
        Assert.True(view.MaintainPresence.IsChecked);
        Toggle(view.MaintainPresence);
        Toggle(view.AutoUpdate);
        Switch(panel, "主播");
        Assert.Equal("主播", Selected(panel));
        Assert.Contains("主播模式", (string)panel.Reset.ToolTip);
        Assert.False(view.MaintainPresence.IsChecked);
        Assert.True(view.ShowComposer.IsChecked);
        Assert.Contains(new ToolbarItem(ToolbarAction.Composer, ToolbarVisibility.Overflow), settings.Toolbar);
        Assert.Contains(new ToolbarItem(ToolbarAction.Settings, ToolbarVisibility.Visible), settings.Toolbar);
        Assert.False(view.KeepImportantUnread.IsChecked);
        Assert.False(view.OnlyUnread.IsChecked);
        Assert.Equal(ReadMode.Manual, settings.GetReadMode(LiveEventKind.Gift));
        Assert.Equal(ReadMode.OnDisplay, settings.GetReadMode(LiveEventKind.Follow));
        Assert.All(Enum.GetValues<LiveEventKind>(), kind =>
            Assert.Equal(LiveEventOptions.DefaultVisible(kind, DisplayPreset.Streamer), settings.IsEventVisible(kind)));
        Assert.Equal("恢复推荐", view.EventsPanel.ResetEvents.Content);
        Assert.False(view.EventsPanel.ResetEvents.IsEnabled);
        Assert.Equal(3, changes);
        Switch(panel, "观众");
        Assert.True(view.ShowComposer.IsChecked);
        Assert.False(view.KeepImportantUnread.IsChecked);
        Assert.Empty(settings.EventReadModes);
        Assert.Equal(ReadMode.Silent, settings.GetReadMode(LiveEventKind.Gift));
        Assert.Equal(ReadMode.Silent, settings.GetReadMode(LiveEventKind.Follow));
        Assert.False(view.MaintainPresence.IsChecked);
        Assert.False(view.AutoUpdate.IsChecked);
        Assert.Equal("Ctrl+F9", settings.HotKey);
        Assert.Equal(4, changes);
        Assert.Equal(2, switches);
    });

    [Fact]
    public Task ResetRestoresAccountPresenceOnlyForTheActiveMode() => host.RunAsync(() =>
    {
        SettingsView view = new();
        AppSettings settings = new();
        view.Open(settings, null, true);
        Assert.True(view.MaintainPresence.IsChecked);
        Switch(view.PresetPanel, "主播");
        Assert.False(view.MaintainPresence.IsChecked);
        Toggle(view.MaintainPresence);
        Switch(view.PresetPanel, "观众");
        Assert.True(view.MaintainPresence.IsChecked);
        Toggle(view.MaintainPresence);
        Assert.False(view.MaintainPresence.IsChecked);
        Click(view.PresetPanel.Reset);
        Assert.True(view.MaintainPresence.IsChecked);
        Switch(view.PresetPanel, "主播");
        Assert.True(view.MaintainPresence.IsChecked);
        Click(view.PresetPanel.Reset);
        Assert.False(view.MaintainPresence.IsChecked);
        Switch(view.PresetPanel, "观众");
        Assert.True(view.MaintainPresence.IsChecked);
    });

    [Fact]
    public Task BothModesSaveEditsAndResetOnlyTheActiveMode() => host.RunAsync(() =>
    {
        AppSettings settings = new()
        { Width = 943, Height = 624, OnTop = false };
        settings.SetReadMode(LiveEventKind.Gift, ReadMode.Manual);
        SettingsView view = new();
        PresetSettingsView panel = view.PresetPanel;
        view.Open(settings, null, true);
        Toggle(view.ShowComposer);
        Toggle(view.ShowMessagePins);
        Toggle(view.OnlyUnread);
        settings.Toolbar = [.. settings.Toolbar.Reverse()];
        ToolbarItem[] viewerButtons = settings.Toolbar.ToArray();
        settings.ChatLayout = new() { Columns = 3 };
        Switch(panel, "主播");
        Assert.False(view.OnlyUnread.IsChecked);
        Assert.True(view.ShowComposer.IsChecked);
        Toggle(view.ShowComposer);
        Assert.False(settings.ShowComposer);
        Toggle(view.ShowMessagePins);
        settings.ChatLayout = new() { Columns = 1 };
        settings.Toolbar = [.. settings.Toolbar.Select(item => item with { Visibility = ToolbarVisibility.Overflow })];
        Switch(panel, "观众");
        Assert.Equal(3, settings.ChatLayout.Columns);
        Assert.False(view.ShowComposer.IsChecked);
        Assert.True(view.ShowMessagePins.IsChecked);
        Assert.True(view.OnlyUnread.IsChecked);
        Assert.True(view.SplitColumns.IsChecked);
        Assert.Equal(viewerButtons, settings.Toolbar);
        Switch(panel, "主播");
        Assert.False(view.ShowComposer.IsChecked);
        Assert.False(view.ShowMessagePins.IsChecked);
        Assert.True(view.SingleColumn.IsChecked);
        Assert.Equal(1, settings.ChatLayout.Columns);
        Assert.All(settings.Toolbar, item => Assert.Equal(ToolbarVisibility.Overflow, item.Visibility));
        Click(panel.Reset);
        Assert.Equal("主播", Selected(panel));
        Assert.True(view.ShowComposer.IsChecked);
        Assert.True(view.ShowMessagePins.IsChecked);
        Assert.True(view.SplitColumns.IsChecked);
        Assert.Equal(2, settings.ChatLayout.Columns);
        Assert.Equal(settings.DefaultToolbar, settings.Toolbar);
        Assert.False(settings.OnlyUnread);
        Assert.Equal(943, settings.Width);
        Assert.Equal(624, settings.Height);
        Assert.False(settings.OnTop);
        Switch(panel, "观众");
        Assert.Equal(3, settings.ChatLayout.Columns);
        Assert.Equal(viewerButtons, settings.Toolbar);
        Assert.False(view.ShowComposer.IsChecked);
        Assert.True(view.OnlyUnread.IsChecked);
        Click(panel.Reset);
        Assert.True(view.ShowComposer.IsChecked);
        Assert.False(view.ShowMessagePins.IsChecked);
        Assert.True(view.SingleColumn.IsChecked);
        Assert.Equal(1, settings.ChatLayout.Columns);
        Assert.Equal(settings.DefaultToolbar, settings.Toolbar);
        Assert.False(settings.OnlyUnread);
        Assert.Empty(settings.EventReadModes);
        Assert.Equal(Visibility.Collapsed, view.UnreadOptions.Visibility);
    });

    [Fact]
    public Task AppearanceIsSharedWhileEachModeRetainsItsMessageDetails() => host.RunAsync(() =>
    {
        AppSettings settings = new();
        SettingsView view = new();
        view.Open(settings, null, true);
        PresetSettingsView panel = view.PresetPanel;
        view.LightMode.IsChecked = true;
        view.LightMode.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        view.OpacitySlider.Value = 57;
        view.ForegroundSlider.Value = 92;
        view.FontSlider.Value = 16;
        Toggle(view.OnTop);
        Toggle(view.HighContrast);
        Toggle(view.ShowWealthLevel);
        Toggle(view.ShowRoomAdmin);
        Toggle(view.ShowUserTitle);
        Toggle(view.ShowChatBubble);
        Toggle(view.ShowGiftPrice);
        Assert.Equal("观众", Selected(panel));
        Switch(panel, "主播");
        Assert.True(view.LightMode.IsChecked);
        Assert.Equal(57, view.OpacitySlider.Value);
        Assert.Equal(92, view.ForegroundSlider.Value);
        Assert.Equal(16, view.FontSlider.Value);
        Assert.False(view.OnTop.IsChecked);
        Assert.True(view.HighContrast.IsChecked);
        Assert.True(view.ShowWealthLevel.IsChecked);
        Assert.True(view.ShowRoomAdmin.IsChecked);
        Assert.True(view.ShowUserTitle.IsChecked);
        Assert.True(view.ShowChatBubble.IsChecked);
        Assert.True(view.ShowGiftPrice.IsChecked);
        Toggle(view.ShowNickname);
        view.FontSlider.Value = 17;
        Assert.Equal("主播", Selected(panel));
        Switch(panel, "观众");
        Assert.True(view.ShowNickname.IsChecked);
        Assert.False(view.ShowWealthLevel.IsChecked);
        Assert.False(view.ShowRoomAdmin.IsChecked);
        Assert.False(view.ShowUserTitle.IsChecked);
        Assert.False(view.ShowChatBubble.IsChecked);
        Assert.False(view.ShowGiftPrice.IsChecked);
        Click(panel.Reset);
        Assert.True(view.ShowWealthLevel.IsChecked);
        Assert.True(view.ShowRoomAdmin.IsChecked);
        Assert.True(view.ShowUserTitle.IsChecked);
        Assert.True(view.ShowChatBubble.IsChecked);
        Assert.True(view.ShowGiftPrice.IsChecked);
        Assert.True(view.LightMode.IsChecked);
        Assert.Equal(57, view.OpacitySlider.Value);
        Assert.Equal(92, view.ForegroundSlider.Value);
        Assert.Equal(17, view.FontSlider.Value);
        Assert.False(view.OnTop.IsChecked);
        Assert.True(view.HighContrast.IsChecked);
        Switch(panel, "主播");
        Assert.False(view.ShowNickname.IsChecked);
        Click(panel.Reset);
        Assert.True(view.ShowNickname.IsChecked);
    });

    [Fact]
    public Task RestoringRecommendationsKeepsReadingEditsButResettingTheModeClearsThem() => host.RunAsync(() =>
    {
        AppSettings settings = new();
        SettingsView view = new();
        view.Open(settings, null, true);
        Switch(view.PresetPanel, "主播");
        EventSettingsView panel = view.EventsPanel;
        Dictionary<LiveEventKind, EventSettingRow> rows = panel.EventSections.Children.Cast<StackPanel>()
            .SelectMany(group => group.Children.Cast<EventSettingRow>())
            .ToDictionary(row => row.Kind);
        EventSettingRow entry = rows[LiveEventKind.Enter];
        EventSettingRow follow = rows[LiveEventKind.Follow];
        CheckBox online = panel.StatisticsGrid.Children.Cast<CheckBox>().Single(box =>
            (LiveEventKind)box.Tag == LiveEventKind.Online);
        Assert.True(entry.VisibilityToggle.IsChecked);
        Assert.True(online.IsChecked);
        Assert.True(entry.OnDisplay.IsChecked);
        Assert.True(follow.OnDisplay.IsChecked);
        Select(follow.Manual);
        Toggle(entry.VisibilityToggle);
        Toggle(online);
        Toggle(view.OnlyUnread);
        Toggle(view.KeepImportantUnread);
        Assert.Equal("主播", Selected(view.PresetPanel));
        Switch(view.PresetPanel, "观众");
        Assert.True(view.ShowComposer.IsChecked);
        Assert.False(entry.VisibilityToggle.IsChecked);
        Assert.False(online.IsChecked);
        Assert.True(follow.Silent.IsChecked);
        Assert.True(entry.Silent.IsChecked);
        Assert.Equal(Visibility.Hidden, follow.FollowPreset.Visibility);
        Assert.False(view.OnlyUnread.IsChecked);
        Assert.False(view.KeepImportantUnread.IsChecked);
        Assert.False(panel.ResetEvents.IsEnabled);
        Switch(view.PresetPanel, "主播");
        Assert.True(view.ShowComposer.IsChecked);
        Assert.False(entry.VisibilityToggle.IsChecked);
        Assert.False(online.IsChecked);
        Assert.True(follow.Manual.IsChecked);
        Assert.Equal(Visibility.Visible, follow.FollowPreset.Visibility);
        Assert.True(view.OnlyUnread.IsChecked);
        Assert.True(view.KeepImportantUnread.IsChecked);
        Assert.True(panel.ResetEvents.IsEnabled);
        Assert.Equal("恢复推荐", panel.ResetEvents.Content);
        Click(panel.ResetEvents);
        Assert.True(entry.VisibilityToggle.IsChecked);
        Assert.True(online.IsChecked);
        Assert.Empty(settings.EventVisibility);
        Assert.False(panel.ResetEvents.IsEnabled);
        Assert.True(settings.OnlyUnread);
        Assert.True(settings.KeepImportantUnread);
        Assert.Equal(ReadMode.Manual, settings.GetReadMode(LiveEventKind.Follow));
        Toggle(online);
        Click(view.PresetPanel.Reset);
        Assert.True(online.IsChecked);
        Assert.False(view.OnlyUnread.IsChecked);
        Assert.False(view.KeepImportantUnread.IsChecked);
        Assert.True(follow.OnDisplay.IsChecked);
        Assert.Equal(Visibility.Hidden, follow.FollowPreset.Visibility);
        Assert.Empty(settings.EventReadModes);
        Assert.Empty(settings.EventVisibility);
    });

    [Theory]
    [InlineData(240)]
    [InlineData(334)]
    public Task PresetsAndReadingSwitchesFitTheSettingsViewport(int width) => host.RunAsync(() =>
    {
        SettingsView view = new()
        { FontSize = 13 };
        AppSettings settings = new();
        settings.SwitchPreset("主播");
        view.Open(settings, null, true);
        PresetSettingsView panel = view.PresetPanel;
        view.ComposerToggle.IsChecked = true;
        view.Measure(new Size(width, 518));
        view.Arrange(new Rect(0, 0, width, 518));
        view.UpdateLayout();
        foreach (CheckBox option in new[]
        {
            view.ShowComposer,
            view.ComposerMedal,
            view.ComposerCounter,
            view.ComposerTranslation,
            view.ComposerStyle,
            view.ComposerEmoji,
            view.ComposerLike,
            view.OnlyUnread,
            view.KeepImportantUnread
        })
        {
            TextBlock label = new()
            { Text = (string)option.Content, FontSize = option.FontSize, FontFamily = option.FontFamily };
            label.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            Assert.True(label.DesiredSize.Width + 34 <= option.ActualWidth);
            Assert.True(option.TranslatePoint(new Point(option.ActualWidth, 0), view).X <= width);
        }
        foreach (FrameworkElement item in new FrameworkElement[]
        {
            panel.Viewer,
            panel.Streamer,
            panel.Reset,
            view.Shortcuts
        })
        {
            Assert.True(item.ActualWidth > 0);
            Assert.True(item.TranslatePoint(new Point(item.ActualWidth, 0), view).X <= width);
        }
    });
}
