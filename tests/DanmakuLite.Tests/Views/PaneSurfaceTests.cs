using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using DanmakuLite.Models.Layout;
using DanmakuLite.Themes;
using DanmakuLite.ViewModels;
using DanmakuLite.Views;
using DanmakuLite.Views.Workspace;

namespace DanmakuLite.Tests.Views;

[Collection(nameof(WpfCollection))]
public sealed class PaneSurfaceTests(WpfTestHost host)
{
    private static MessagePane CreatePane(FeedGroup groups) =>
        new(groups, new ChatViewModel(), new ChatView().PaneHost.Templates, () => { });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task PendingBadgeAlwaysUsesTheThemeHighlight(bool light) => host.RunAsync(() =>
    {
        MessagePane pane = CreatePane(FeedGroup.Gift);
        PaneSurface surface = new(pane, false);
        ThemePalette.Apply(surface, light);
        pane.UnreadCount = 3;
        surface.UpdateUnread(manual: false);
        Assert.True(surface.MarkPaneRead.IsEnabled);
        Assert.Equal("待处理 3", surface.Pending.Text);
        Assert.Equal(Visibility.Visible, surface.PendingBadge.Visibility);
        Assert.Same(surface.FindResource("Gold"), surface.PendingBadge.Background);
        Assert.Same(surface.FindResource("OnGold"), surface.Pending.Foreground);
        Assert.Equal(13, surface.Pending.FontSize);
        Assert.Equal(FontWeights.SemiBold, surface.Pending.FontWeight);

        pane.UnreadCount = 0;
        surface.UpdateUnread(manual: false);
        Assert.Equal(Visibility.Collapsed, surface.Pending.Visibility);
        Assert.Equal(Visibility.Collapsed, surface.PendingBadge.Visibility);
        Assert.False(surface.MarkPaneRead.IsEnabled);
        Assert.Equal(Visibility.Collapsed, surface.MarkPaneRead.Visibility);

        surface.UpdateUnread(manual: true);
        Assert.Equal(Visibility.Visible, surface.MarkPaneRead.Visibility);
        Assert.Equal(Visibility.Collapsed, surface.PendingBadge.Visibility);
    });

    [Theory]
    [InlineData(false, 244, 100)]
    [InlineData(true, 238, 72)]
    public Task NarrowHeaderWrapsTheCountAndButtonTogether(bool floating, int width, int height) => host.RunAsync(() =>
    {
        MessagePane pane = CreatePane(FeedGroup.Gift | FeedGroup.SuperChat | FeedGroup.Guard);
        PaneSurface surface = new(pane, floating);
        pane.UnreadCount = 1500;
        surface.UpdateUnread(manual: true);
        surface.Measure(new Size(width, height));
        surface.Arrange(new Rect(0, 0, width, height));
        surface.UpdateLayout();

        Thumb first = surface.Handles.Children.OfType<Thumb>().First();
        Border badge = surface.PendingBadge;
        Button button = surface.MarkPaneRead;
        Assert.Equal("待处理 1500", surface.Pending.Text);
        Assert.True(surface.Pending.ActualWidth > 0);
        Assert.True(badge.TranslatePoint(default, surface)
            .Y >= first.TranslatePoint(new Point(0, first.ActualHeight), surface).Y);
        Point badgeEnd = badge.TranslatePoint(new Point(badge.ActualWidth, badge.ActualHeight / 2), surface);
        Point buttonStart = button.TranslatePoint(new Point(0, button.ActualHeight / 2), surface);
        Assert.InRange(buttonStart.X - badgeEnd.X, 0, 6);
        Assert.InRange(Math.Abs(buttonStart.Y - badgeEnd.Y), 0, 1);
        Assert.True(buttonStart.X + button.ActualWidth <= width);
        Assert.True(pane.Feed.ActualHeight > 0);
    });
}
