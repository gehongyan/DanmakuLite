using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using DanmakuLite.Bilibili.Messages;
using DanmakuLite.Models;
using DanmakuLite.Views;

namespace DanmakuLite.Tests.Views;

[Collection(nameof(WpfCollection))]
public sealed class EventSettingsViewTests(WpfTestHost host)
{
    private static IEnumerable<CheckBox> EventOptions(EventSettingsView panel) =>
        panel.EventSections.Children.Cast<UniformGrid>().SelectMany(grid => grid.Children.Cast<CheckBox>());

    private static void Toggle(CheckBox option)
    {
        option.IsChecked = !option.IsChecked;
        option.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
    }

    [Fact]
    public Task EveryEventHasOneSwitchAndOnlyItsOwnSettingChanges() => host.RunAsync(() =>
    {
        var view = new SettingsView();
        var settings = new AppSettings();
        int changes = 0;
        view.Changed += () => changes++;
        view.Open(settings, null, true);
        var panel = view.EventsPanel;
        Assert.False(view.MaintainPresence.IsChecked);
        Assert.Equal(Visibility.Collapsed, panel.EventDisplayOptions.Visibility);
        Assert.Equal(Visibility.Collapsed, panel.StatisticsOptions.Visibility);
        var stats = panel.StatisticsGrid.Children.Cast<CheckBox>().ToArray();
        Assert.NotEmpty(stats);
        Assert.All(stats, box => Assert.False(box.IsChecked));
        var options = EventOptions(panel).Concat(stats).ToDictionary(box => (LiveEventKind)box.Tag);
        Assert.Equal(Enum.GetValues<LiveEventKind>().Length, options.Count);
        Assert.Equal(0, changes);
        foreach (var (kind, box) in options)
        {
            Assert.Equal(LiveEventOptions.Label(kind), box.Content);
            Assert.Equal(LiveEventOptions.DefaultVisible(kind), box.IsChecked);
            Toggle(box);
            Assert.Equal(!LiveEventOptions.DefaultVisible(kind), settings.IsEventVisible(kind));
            Assert.Single(settings.EventVisibility);
            Toggle(box);
            Assert.Empty(settings.EventVisibility);
        }
        Assert.Equal(options.Count * 2, changes);
        Assert.False(settings.MaintainPresence);
    });

    [Fact]
    public Task OnlineStatisticsAndAccountPresenceHaveIndependentStatuses() => host.RunAsync(() =>
    {
        var view = new SettingsView();
        var settings = new AppSettings();
        view.Open(settings, null, true);
        var panel = view.EventsPanel;
        var online = panel.StatisticsGrid.Children.Cast<CheckBox>().Single(box => (LiveEventKind)box.Tag == LiveEventKind.Online);
        int changes = 0;
        view.Changed += () => changes++;
        Assert.Equal(Visibility.Collapsed, view.PresenceStatus.Visibility);
        Assert.Equal("关闭", panel.StatisticsToggle.Tag);
        Toggle(online);
        Assert.Equal($"已开启 1 / {panel.StatisticsGrid.Children.Count} 项", panel.StatisticsToggle.Tag);
        Assert.False(settings.MaintainPresence);
        Assert.Equal(Visibility.Collapsed, view.PresenceStatus.Visibility);
        Toggle(view.MaintainPresence);
        Assert.Equal(Visibility.Visible, view.PresenceStatus.Visibility);
        view.ShowPresence("已进入当前直播间");
        Assert.Equal("已进入当前直播间", view.PresenceStatus.Text);
        Assert.Equal(2, changes);
        Toggle(view.MaintainPresence);
        Assert.Equal(Visibility.Collapsed, view.PresenceStatus.Visibility);
        Assert.True(settings.IsEventVisible(LiveEventKind.Online));
        Assert.Equal(3, changes);
    });

    [Fact]
    public Task RestoreAffectsAllEventGroupsAndStatisticsButKeepsPresenceAndMessageDetails() => host.RunAsync(() =>
    {
        var view = new SettingsView();
        var settings = new AppSettings { ShowNickname = false };
        view.Open(settings, null, true);
        var panel = view.EventsPanel;
        Toggle(view.MaintainPresence);
        Assert.True(settings.MaintainPresence);
        Assert.Empty(settings.EventVisibility);
        Toggle(EventOptions(panel).First());
        Toggle(panel.StatisticsGrid.Children.Cast<CheckBox>().First());
        Assert.Equal(2, settings.EventVisibility.Count);
        view.Open(new AppSettings(), null, true);
        Assert.False(view.MaintainPresence.IsChecked);
        Assert.False(panel.ResetEvents.IsEnabled);
        view.Open(settings, null, true);
        Assert.True(view.MaintainPresence.IsChecked);
        Assert.True(panel.ResetEvents.IsEnabled);
        int changes = 0;
        view.Changed += () => changes++;
        panel.ResetEvents.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert.Equal(1, changes);
        Assert.Empty(settings.EventVisibility);
        Assert.False(settings.ShowNickname);
        Assert.True(settings.MaintainPresence);
        Assert.False(panel.ResetEvents.IsEnabled);
        Assert.All(panel.StatisticsGrid.Children.Cast<CheckBox>(), box => Assert.False(box.IsChecked));
    });

    [Theory]
    [InlineData(334)]
    [InlineData(240)]
    public Task CategoriesKeepSwitchesInsideTheSettingsViewport(int width) => host.RunAsync(() =>
    {
        var view = new SettingsView { FontSize = 13 };
        view.Open(new AppSettings(), null, true);
        var panel = view.EventsPanel;
        panel.EventDisplayToggle.IsChecked = panel.StatisticsToggle.IsChecked = true;
        view.Measure(new Size(width, 518));
        view.Arrange(new Rect(0, 0, width, 518));
        view.UpdateLayout();
        Assert.Equal(Visibility.Visible, panel.EventDisplayOptions.Visibility);
        Assert.Equal(Visibility.Visible, panel.StatisticsOptions.Visibility);
        Assert.True(panel.EventDisplayToggle.ActualHeight > 0);
        foreach (var group in panel.EventGroups.Children.Cast<RadioButton>())
        {
            group.IsChecked = true;
            view.UpdateLayout();
            var visible = Assert.Single(panel.EventSections.Children.Cast<UniformGrid>(),
                grid => grid.Visibility == Visibility.Visible);
            Assert.All(visible.Children.Cast<CheckBox>(), box =>
                Assert.Equal(group.Content, LiveEventOptions.Group((LiveEventKind)box.Tag)));
            foreach (var box in visible.Children.Cast<CheckBox>().Concat(panel.StatisticsGrid.Children.Cast<CheckBox>()))
            {
                Assert.True(box.ActualHeight > 0);
                var label = new TextBlock { Text = (string)box.Content, FontSize = box.FontSize, FontFamily = box.FontFamily };
                label.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                Assert.True(label.DesiredSize.Width + 34 <= box.ActualWidth);
                Assert.True(box.TranslatePoint(new Point(box.ActualWidth, 0), view).X <= width);
            }
        }
    });
}
