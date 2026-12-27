using DanmakuLite.Models.Layout;
using DanmakuLite.Models.Settings;
using DanmakuLite.Views.Messages;
using DanmakuLite.Views.Toolbar;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using DanmakuLite.Bilibili.Messages;
using DanmakuLite.Models;
using DanmakuLite.Themes;
using DanmakuLite.Views;

namespace DanmakuLite.Tests.Views;

[Collection(nameof(WpfCollection))]
public sealed class ActionMenuTests(WpfTestHost host)
{
    private static void Arrange(UIElement element)
    {
        element.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        element.Arrange(new Rect(element.DesiredSize));
        element.UpdateLayout();
    }

    private static T Part<T>(MenuItem item, string name) where T : FrameworkElement =>
        Assert.IsAssignableFrom<T>(item.Template.FindName(name, item));

    [Fact]
    public Task RoomMessageAndShortcutMenusUseTheSameRowsAndPreserveCommandStates() => host.RunAsync(() =>
    {
        var bar = new ShortcutBar();
        bar.Configure(new AppSettings().Toolbar, Screen.Chat, 480, true);
        bar.UpdateAction(ToolbarAction.Pin, true, "窗口置顶", true);
        bar.UpdateAction(ToolbarAction.MarkRead, false, "全部已读", false);
        var messages = new MessageMenu();
        messages.Prepare(new LiveMessage(MessageKind.Chat, "春", "你好", DateTimeOffset.UnixEpoch), true);
        var room = new RoomMenu(() => 101, _ => { }, (_, _) => { });
        foreach (var menu in new ContextMenu[] { room, messages, bar.Menu })
        {
            Arrange(menu);
            Assert.Same(menu.FindResource("ActionMenu"), menu.Style);
            var item = menu.Items.OfType<MenuItem>().First(i => i.Visibility == Visibility.Visible);
            Assert.Equal(32, Part<Border>(item, "Row").ActualHeight);
            Assert.Same(menu.FindResource("Ink"), item.Foreground);
        }

        var pin = bar.Menu.Items.Cast<MenuItem>().Single(i => Equals(i.Tag, ToolbarAction.Pin));
        Assert.Equal(ShortcutBar.Glyph(ToolbarAction.Pin), pin.Icon);
        Assert.Equal(Visibility.Visible, Part<FrameworkElement>(pin, "Check").Visibility);
        var disabled = bar.Menu.Items.Cast<MenuItem>().Single(i => Equals(i.Tag, ToolbarAction.MarkRead));
        Assert.True(Part<Border>(disabled, "Row").Opacity < 1);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task SubmenuShowsSubscriptionStatusAndFollowsTheCurrentPalette(bool light) => host.RunAsync(() =>
    {
        var view = new ChatView();
        var menu = new ContextMenu();
        var colors = new ThemeColors(Foreground: "#536AB3", Accent: "#308653");
        view.Workspace.ApplyAppearance(light, Brushes.Transparent, 1, false, colors);
        view.Workspace.Commands.Populate(menu);
        Arrange(menu);
        var chat = menu.Items.OfType<MenuItem>().Single(i => Equals(i.Tag, FeedGroup.Chat));
        Assert.Equal(Visibility.Visible, Part<FrameworkElement>(chat, "Arrow").Visibility);
        Assert.Equal(chat.InputGestureText, Part<TextBlock>(chat, "Hint").Text);
        Assert.Equal(ThemeColors.Parse(colors.Foreground), ((SolidColorBrush)chat.Foreground).Color);
        var popup = Part<Popup>(chat, "PART_Popup");
        Assert.Same(chat, popup.PlacementTarget);
        Arrange(popup.Child);
        var active = chat.Items.OfType<MenuItem>().Single(i => Equals(i.Tag, LiveEventKind.Chat));
        Assert.Equal(Visibility.Visible, Part<FrameworkElement>(active, "Check").Visibility);
        Assert.Same(menu.FindResource("Ink"), active.Foreground);
        Assert.Same(menu.FindResource("Panel"), Assert.IsType<Border>(popup.Child).Background);
        Assert.Contains(chat.Items.OfType<MenuItem>(), i => i.Tag is LiveEventKind && !i.IsChecked);
        view.Workspace.ApplyAppearance(!light, Brushes.Transparent, 1, false);
        view.Workspace.Commands.PopulateCategory(FeedGroup.Chat, menu);
        Arrange(menu);
        var row = menu.Items.OfType<MenuItem>().First();
        Assert.Same(menu.FindResource("Ink"), row.Foreground);
        Assert.NotEqual(ThemeColors.Parse(colors.Foreground), ((SolidColorBrush)row.Foreground).Color);
    });

    [Fact]
    public Task LongSubscriptionMenuScrollsWithoutDroppingItems() => host.RunAsync(() =>
    {
        var menu = new ContextMenu();
        var view = new ChatView();
        var id = EventGroup.NextId([]);
        var kinds = Enum.GetValues<LiveEventKind>().Where(LiveEventOptions.HasReadMode).ToArray();
        view.Workspace.Commands.SaveGroup(new EventGroup(id, "全部事件", kinds, true), false);
        view.Workspace.Commands.PopulateCategory(id, menu);
        Arrange(menu);
        var scroll = Assert.IsType<ScrollViewer>(Assert.IsType<Border>(VisualTreeHelper.GetChild(menu, 0)).Child);
        Assert.True(scroll.ScrollableHeight > 0);
        Assert.Equal(kinds.Length, menu.Items.OfType<MenuItem>().Count(i => i.Tag is LiveEventKind));
        scroll.ScrollToBottom();
        menu.UpdateLayout();
        Assert.Equal(scroll.ScrollableHeight, scroll.VerticalOffset);
    });
}
