using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using DanmakuLite.Bilibili.Messages;
using DanmakuLite.Models;
using DanmakuLite.Models.Layout;
using DanmakuLite.Models.Settings;
using DanmakuLite.Themes;
using DanmakuLite.ViewModels;
using DanmakuLite.Views;
using DanmakuLite.Views.Messages;
using DanmakuLite.Views.Toolbar;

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
        Assert.IsType<T>(item.Template.FindName(name, item), exactMatch: false);

    [Fact]
    public Task RoomMessageAndShortcutMenusUseTheSameRowsAndPreserveCommandStates() => host.RunAsync(() =>
    {
        ShortcutBar bar = new();
        bar.Configure(new AppSettings().Toolbar, Screen.Chat, 480);
        bar.UpdateAction(ToolbarAction.Pin, true, "窗口置顶", true);
        bar.UpdateAction(ToolbarAction.MarkRead, false, "全部已读", false);
        MessageMenu messages = new(new ChatViewModel());
        messages.Prepare(new LiveMessage(MessageKind.Chat, "春", "你好", DateTimeOffset.UnixEpoch), true);
        RoomMenu room = new(() => 101, _ => { }, (_, _) => { });
        foreach (ContextMenu menu in new[] { room, messages, bar.Menu })
        {
            Arrange(menu);
            Assert.Same(menu.FindResource("ActionMenu"), menu.Style);
            Assert.Equal("Segoe UI, Microsoft YaHei UI, Noto Sans SC", menu.FontFamily.Source);
            MenuItem item = menu.Items.OfType<MenuItem>().First(i => i.Visibility == Visibility.Visible);
            Assert.Equal(32, Part<Border>(item, "Row").ActualHeight);
            Assert.Same(menu.FindResource("Ink"), item.Foreground);
        }

        MenuItem pin = bar.Menu.Items.Cast<MenuItem>().Single(i => Equals(i.Tag, ToolbarAction.Pin));
        Assert.Equal(ShortcutBar.Glyph(ToolbarAction.Pin), pin.Icon);
        Assert.Equal(Visibility.Visible, Part<FrameworkElement>(pin, "Check").Visibility);
        MenuItem disabled = bar.Menu.Items.Cast<MenuItem>().Single(i => Equals(i.Tag, ToolbarAction.MarkRead));
        Assert.True(Part<Border>(disabled, "Row").Opacity < 1);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task SubmenuShowsSubscriptionStatusAndFollowsTheCurrentPalette(bool light) => host.RunAsync(() =>
    {
        ChatView view = new();
        ContextMenu menu = new();
        ThemeColors colors = new(Foreground: "#536AB3", Accent: "#308653");
        view.Workspace.ApplyAppearance(light, Brushes.Transparent, 1, false, colors);
        view.Workspace.Commands.Populate(menu);
        Arrange(menu);
        MenuItem chat = menu.Items.OfType<MenuItem>().Single(i => Equals(i.Tag, FeedGroup.Chat));
        Assert.Equal(Visibility.Visible, Part<FrameworkElement>(chat, "Arrow").Visibility);
        Assert.Equal(chat.InputGestureText, Part<TextBlock>(chat, "Hint").Text);
        Assert.Equal(WpfColor.Parse(colors.Foreground), ((SolidColorBrush)chat.Foreground).Color);
        Popup popup = Part<Popup>(chat, "PART_Popup");
        Assert.Same(chat, popup.PlacementTarget);
        Arrange(popup.Child);
        MenuItem active = chat.Items.OfType<MenuItem>().Single(i => Equals(i.Tag, LiveEventKind.Chat));
        Assert.Equal(Visibility.Visible, Part<FrameworkElement>(active, "Check").Visibility);
        Assert.Same(menu.FindResource("Ink"), active.Foreground);
        Assert.Same(menu.FindResource("Panel"), Assert.IsType<Border>(popup.Child).Background);
        Assert.Contains(chat.Items.OfType<MenuItem>(), i => i.Tag is LiveEventKind && !i.IsChecked);
        view.Workspace.ApplyAppearance(!light, Brushes.Transparent, 1, false);
        view.Workspace.Commands.PopulateCategory(FeedGroup.Chat, menu);
        Arrange(menu);
        MenuItem row = menu.Items.OfType<MenuItem>().First();
        Assert.Same(menu.FindResource("Ink"), row.Foreground);
        Assert.NotEqual(WpfColor.Parse(colors.Foreground), ((SolidColorBrush)row.Foreground).Color);
    });

    [Fact]
    public Task LongSubscriptionMenuScrollsWithoutDroppingItems() => host.RunAsync(() =>
    {
        ContextMenu menu = new();
        ChatView view = new();
        FeedGroup id = EventGroup.NextId([]);
        LiveEventKind[] kinds = Enum.GetValues<LiveEventKind>().Where(LiveEventOptions.HasReadMode).ToArray();
        view.Workspace.Commands.SaveGroup(new EventGroup(id, "全部事件", kinds), false);
        view.Workspace.Commands.PopulateCategory(id, menu);
        Arrange(menu);
        ScrollViewer scroll = Assert.IsType<ScrollViewer>(Assert.IsType<Border>(VisualTreeHelper.GetChild(menu, 0))
            .Child);
        Assert.True(scroll.ScrollableHeight > 0);
        Assert.Equal(kinds.Length, menu.Items.OfType<MenuItem>().Count(i => i.Tag is LiveEventKind));
        scroll.ScrollToBottom();
        menu.UpdateLayout();
        Assert.Equal(scroll.ScrollableHeight, scroll.VerticalOffset);
    });
}
