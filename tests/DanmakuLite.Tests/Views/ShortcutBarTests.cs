using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using DanmakuLite.Models;
using DanmakuLite.Models.Layout;
using DanmakuLite.Models.Settings;
using DanmakuLite.Views;
using DanmakuLite.Views.Toolbar;

namespace DanmakuLite.Tests.Views;

[Collection(nameof(WpfCollection))]
public sealed class ShortcutBarTests(WpfTestHost host)
{
    private static void Layout(ShortcutBar bar, ToolbarItem[] order, Screen screen = Screen.Chat,
        double width = 720, bool hover = false, bool split = false)
    {
        bar.Configure(order, screen, width, hover, split);
        bar.Measure(new Size(width, 48));
        bar.Arrange(new Rect(bar.DesiredSize));
        bar.UpdateLayout();
    }

    private static Button[] Visible(ShortcutBar bar) =>
        bar.Children.OfType<Button>().Where(button => button.Visibility == Visibility.Visible).ToArray();

    private static ToolbarAction[] Commands(ShortcutBar bar) =>
        bar.Menu.Items.Cast<MenuItem>().Select(item => Assert.IsType<ToolbarAction>(item.Tag)).ToArray();

    private static void AssertButtons(ShortcutBar bar, params ToolbarAction[] expected) =>
        Assert.Equal(expected, Visible(bar).Select(button => Assert.IsType<ToolbarAction>(button.Tag)));

    [Fact]
    public Task HeaderAndMenuFollowTheSelectedOrderAndHoverOnlyRevealsHoverActions() => host.RunAsync(() =>
    {
        ShortcutBar bar = new();
        ToolbarItem[] order = Enum.GetValues<ToolbarAction>().OrderDescending().Select(action => new ToolbarItem(action,
            action switch
            {
                ToolbarAction.Settings or ToolbarAction.Pin => ToolbarVisibility.Visible,
                ToolbarAction.Pause => ToolbarVisibility.OnHover,
                _ => ToolbarVisibility.Overflow
            })).ToArray();
        Layout(bar, order);
        AssertButtons(bar, ToolbarAction.Settings, ToolbarAction.Pin);
        Assert.Equal(order.Select(item => item.Action), Commands(bar));
        Layout(bar, order, hover: true);
        AssertButtons(bar, ToolbarAction.Settings, ToolbarAction.Pause, ToolbarAction.Pin);
        Layout(bar, order);
        AssertButtons(bar, ToolbarAction.Settings, ToolbarAction.Pin);

        ToolbarItem[] reversed = Enumerable.Reverse(order).ToArray();
        Layout(bar, reversed, hover: true);
        AssertButtons(bar, ToolbarAction.Pin, ToolbarAction.Pause, ToolbarAction.Settings);
        Assert.Equal(reversed.Select(item => item.Action), Commands(bar));
    });

    [Fact]
    public Task MovingEverythingToTheMenuLeavesNoEllipsisEvenWhenHovered() => host.RunAsync(() =>
    {
        ShortcutBar bar = new();
        ToolbarItem[] order = ToolbarItem.Defaults("主播");
        Layout(bar, order, width: 240);
        Assert.Contains(Visible(bar), button => button.Tag == null);
        ToolbarItem[] hidden = order.Select(item => item with { Visibility = ToolbarVisibility.Overflow }).ToArray();
        foreach (Screen screen in new[] { Screen.Chat, Screen.Rooms, Screen.Settings })
        {
            Layout(bar, hidden, screen, width: 240, hover: true);
            Assert.Empty(Visible(bar));
            Assert.Equal(0, bar.DesiredSize.Width);
            Assert.Equal(hidden.Select(item => item.Action), Commands(bar));
        }
    });

    [Fact]
    public Task NarrowWindowsReserveOneOverflowSlotAndRestoreAllButtonsAfterWidening() => host.RunAsync(() =>
    {
        ShortcutBar bar = new();
        ToolbarItem[] order = ToolbarItem.Defaults("主播");
        foreach ((Screen screen, int count, int reserve) in new[] { (Screen.Chat, 3, 111), (Screen.Rooms, 1, 168) })
        {
            ToolbarAction[] pinned = order.Where(item => item.Visibility == ToolbarVisibility.Visible
                && (screen == Screen.Chat || item.Action != ToolbarAction.AddPanel))
                .Select(item => item.Action).ToArray();
            Layout(bar, order, screen, 240);
            Button[] buttons = Visible(bar);
            Assert.Equal(count + 1, buttons.Length);
            Assert.Equal(pinned.Take(count), buttons.Take(count).Select(button => (ToolbarAction)button.Tag));
            Assert.Null(buttons[^1].Tag);
            Assert.Equal("更多快捷操作", AutomationProperties.GetName(buttons[^1]));
            Assert.True(bar.DesiredSize.Width <= 240 - reserve);
            Assert.Equal(order.Select(item => item.Action), Commands(bar));
            Layout(bar, order, screen);
            AssertButtons(bar, pinned);
        }
    });

    [Fact]
    public Task AddPanelSupportsBothLayoutsAndExitOnlyAppearsWhenConfigured() => host.RunAsync(() =>
    {
        ShortcutBar bar = new();
        ToolbarItem[] order = ToolbarItem.Defaults("主播");
        List<ToolbarAction> actions = new();
        bar.ActionRequested += actions.Add;
        Layout(bar, order, split: true);
        AssertButtons(bar, ToolbarAction.Pin, ToolbarAction.Pause, ToolbarAction.OnlyUnread, ToolbarAction.MarkRead,
            ToolbarAction.AddPanel, ToolbarAction.Settings, ToolbarAction.Hide);
        Assert.Equal(ToolbarAction.Exit, Commands(bar)[^1]);
        Visible(bar).Single(b => Equals(b.Tag, ToolbarAction.AddPanel))
            .RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        ToolbarItem[] customized = order.Select(item => item.Action is ToolbarAction.AddPanel or ToolbarAction.Exit
            ? item with { Visibility = ToolbarVisibility.OnHover } : item).ToArray();
        Layout(bar, customized, split: true);
        Assert.DoesNotContain(Visible(bar), b => b.Tag is ToolbarAction.AddPanel or ToolbarAction.Exit);
        Layout(bar, customized, hover: true, split: true);
        Assert.Equal(ToolbarAction.Exit, Visible(bar)[^1].Tag);
        Visible(bar)[^1].RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Assert.Equal([ToolbarAction.AddPanel, ToolbarAction.Exit], actions);
        Layout(bar, customized, hover: true);
        Assert.Contains(Visible(bar), b => Equals(b.Tag, ToolbarAction.AddPanel));
        Layout(bar, customized, Screen.Rooms, hover: true);
        Assert.DoesNotContain(Visible(bar), b => Equals(b.Tag, ToolbarAction.AddPanel));
        Assert.Contains(ToolbarAction.AddPanel, Commands(bar));
    });

    [Fact]
    public Task CurrentReadIsIndependentOfReadAllAndHiddenInSplitChat() => host.RunAsync(() =>
    {
        ShortcutBar bar = new();
        List<ToolbarAction> actions = new();
        bar.ActionRequested += actions.Add;
        ToolbarItem[] order = ToolbarItem.Defaults("主播");
        Layout(bar, order);
        Assert.DoesNotContain(Visible(bar), b => Equals(b.Tag, ToolbarAction.MarkCurrentRead));
        MenuItem command = bar.Menu.Items.Cast<MenuItem>().Single(item =>
            Equals(item.Tag, ToolbarAction.MarkCurrentRead));
        Assert.Equal(Visibility.Visible, command.Visibility);
        command.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        ToolbarItem[] customized = order.Select(item => item.Action == ToolbarAction.MarkCurrentRead
            ? item with { Visibility = ToolbarVisibility.Visible } : item).ToArray();
        Layout(bar, customized);
        Button current = Visible(bar).Single(b => Equals(b.Tag, ToolbarAction.MarkCurrentRead));
        Button all = Visible(bar).Single(b => Equals(b.Tag, ToolbarAction.MarkRead));
        Assert.NotEqual(current.Content, all.Content);
        current.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        all.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Assert.Equal([ToolbarAction.MarkCurrentRead, ToolbarAction.MarkCurrentRead, ToolbarAction.MarkRead], actions);
        Layout(bar, customized, split: true);
        Assert.Equal(Visibility.Collapsed, current.Visibility);
        Assert.Equal(Visibility.Collapsed, command.Visibility);
        Assert.Equal(Visibility.Visible, all.Visibility);
        Layout(bar, customized, Screen.Settings, split: true);
        Assert.Equal(Visibility.Visible, command.Visibility);
        Assert.Equal(Visibility.Collapsed, current.Visibility);
        Layout(bar, customized);
        Assert.Equal(Visibility.Visible, current.Visibility);
    });

    [Fact]
    public Task PanelMenuOffersUnsubscribedGroupsAndSplitsEnabledGroupsOnce() => host.RunAsync(() =>
    {
        ChatView view = new();
        AppSettings settings = new()
        { ChatLayout = new ChatLayout { Columns = 2 } };
        view.Configure(settings, false);
        view.Measure(new Size(870, 460));
        view.Arrange(new Rect(0, 0, 870, 460));
        view.UpdateLayout();
        ShortcutBar bar = new();
        bar.PopulatePanelMenu(view.Workspace);
        MenuItem Item(FeedGroup group) => bar.PanelMenu.Items.OfType<MenuItem>().Single(i => Equals(i.Tag, group));
        Assert.Equal("未订阅", Item(FeedGroup.Entrance).InputGestureText);
        Assert.Equal("已独立", Item(FeedGroup.Chat).InputGestureText);
        Assert.True(Item(FeedGroup.Captions).IsEnabled);
        Assert.True(Item(FeedGroup.Rank).IsEnabled);
        Assert.True(Item(FeedGroup.Gift).IsEnabled);
        Item(FeedGroup.Gift).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        Assert.Equal(FeedGroup.Gift, view.Workspace.For(FeedGroup.Gift).Groups);
        bar.PopulatePanelMenu(view.Workspace);
        Assert.False(Item(FeedGroup.Gift).IsEnabled);
    });

    [Fact]
    public Task ButtonsAndMenuShareActionStateAndDispatchEachClickExactlyOnce() => host.RunAsync(() =>
    {
        ShortcutBar bar = new();
        List<ToolbarAction> requested = [];
        bar.ActionRequested += requested.Add;
        ToolbarItem[] order = ToolbarItem.Defaults("主播");
        Layout(bar, order);
        Button pause = Assert.Single(Visible(bar), button => Equals(button.Tag, ToolbarAction.Pause));
        MenuItem command = Assert.Single(bar.Menu.Items.Cast<MenuItem>(), item =>
            Equals(item.Tag, ToolbarAction.Pause));
        Assert.True(bar.UpdateAction(ToolbarAction.Pause, false, "尚未连接", false));
        Assert.False(pause.IsEnabled);
        Assert.False(command.IsEnabled);
        Assert.True(bar.UpdateAction(ToolbarAction.Pause, true, "继续滚动", true));
        Assert.False(bar.UpdateAction(ToolbarAction.Pause, true, "继续滚动", true));
        Assert.True(pause.IsEnabled && command.IsEnabled && command.IsChecked);
        Assert.Equal("继续滚动", pause.ToolTip);
        Assert.Equal(pause.ToolTip, command.Header);
        Assert.Equal("继续滚动", AutomationProperties.GetName(pause));
        pause.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

        Layout(bar, order, Screen.Rooms, 240);
        Assert.Equal(Visibility.Collapsed, pause.Visibility);
        command.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        Assert.Equal([ToolbarAction.Pause, ToolbarAction.Pause], requested);
        Assert.True(bar.UpdateAction(ToolbarAction.Pause, true, "暂停滚动", false));
        Assert.False(command.IsChecked);
        Assert.Equal("暂停滚动", command.Header);
    });

    [Fact]
    public Task SettingsHeaderRetainsOnlyTheHideButtonAndHonorsItsVisibility() => host.RunAsync(() =>
    {
        ShortcutBar bar = new();
        ToolbarItem[] order = ToolbarItem.Defaults("主播");
        Layout(bar, order, Screen.Settings, 240, hover: true);
        AssertButtons(bar, ToolbarAction.Hide);
        ToolbarItem[] hoverOnly = order.Select(item => item.Action == ToolbarAction.Hide
            ? item with { Visibility = ToolbarVisibility.OnHover } : item).ToArray();
        Layout(bar, hoverOnly, Screen.Settings);
        Assert.Empty(Visible(bar));
        Layout(bar, hoverOnly, Screen.Settings, hover: true);
        AssertButtons(bar, ToolbarAction.Hide);
        Layout(bar, order, Screen.Rooms, width: 336);
        AssertButtons(bar, ToolbarAction.Pin, ToolbarAction.Pause, ToolbarAction.OnlyUnread,
            ToolbarAction.MarkRead, ToolbarAction.Settings, ToolbarAction.Hide);
        Assert.Contains(ToolbarAction.Settings, Commands(bar));
        Layout(bar, ToolbarItem.Defaults("观众"), width: 336);
        AssertButtons(bar, ToolbarAction.Pin, ToolbarAction.Mini, ToolbarAction.Captions, ToolbarAction.AddPanel,
            ToolbarAction.Settings, ToolbarAction.Hide);
    });
}
