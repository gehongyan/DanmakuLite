using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using DanmakuLite.Effects;
using DanmakuLite.Models.Layout;
using DanmakuLite.Shell;
using DanmakuLite.Views.Workspace;

namespace DanmakuLite.Tests.Views;

[Collection(nameof(WpfCollection))]
public sealed class FloatingFeedWindowTests(WpfTestHost host)
{
    private static Window CreateOwner() => new() { ShowInTaskbar = false, ShowActivated = false };

    [Fact]
    public async Task ClosingDialogsForTheBossKeyNeverDocksFloatingFeeds()
    {
        Window? owner = null;
        FloatingFeedWindow? feed = null;
        int dockRequests = 0;
        try
        {
            await host.RunAsync(() =>
            {
                owner = CreateOwner();
                feed = new FloatingFeedWindow(owner, new FloatingPane(FeedGroup.Chat, 40, 60), new Grid(), "弹幕");
                feed.DockRequested += () => dockRequests++;
                Window dialog = new() { Owner = owner, ShowInTaskbar = false };
                Assert.Contains(dialog, owner.OwnedWindows.OfType<Window>());
                OwnedDialogs.Close(owner);
                Assert.Same(feed, Assert.Single(owner.OwnedWindows.OfType<Window>()));
            });

            // 浮窗会把停靠延迟到 Closing 返回之后。
            await host.RunAsync(() => Assert.Equal(0, dockRequests));
        }
        finally
        {
            await host.RunAsync(() =>
            {
                feed?.Dismiss();
                owner?.Close();
            });
        }
    }

    [Fact]
    public Task FloatingViewportSignalsOncePerDragAndStopsOnDismiss() => host.RunAsync(() =>
    {
        Window owner = CreateOwner();
        Grid feed = new();
        FloatingFeedWindow window = new(owner, new FloatingPane(FeedGroup.Chat, 40, 60), feed, "弹幕");
        try
        {
            int starts = 0;
            window.ResizeStarted += () => starts++;
            window.Opacity = 0;
            window.Show();
            window.UpdateLayout();
            ResizeViewport viewport = Assert.IsType<ResizeViewport>(feed.Parent);
            viewport.BeginResize();
            viewport.BeginResize();
            Assert.True(window.IsResizing);
            Assert.Equal(1, starts);
            viewport.FinishResize();
            Assert.False(window.IsResizing);
            viewport.BeginResize();
            Assert.Equal(2, starts);
            window.Dismiss();
            Assert.False(window.IsResizing);
            Assert.Null(feed.Parent);
        }
        finally
        {
            window.Dismiss();
            owner.Close();
        }
    });

    [Fact]
    public Task AppearanceAffectsTheForegroundOnlyAndDismissingReleasesTheFeed() => host.RunAsync(() =>
    {
        Window owner = CreateOwner();
        Grid feed = new();
        FloatingFeedWindow window = new(owner, new FloatingPane(FeedGroup.Chat, 40, 60), feed, "弹幕");
        try
        {
            Assert.False(window.IsVisible);
            Assert.False(window.ShowInTaskbar);
            Assert.True(window.AllowsTransparency);
            Assert.Equal(ResizeMode.CanResize, window.ResizeMode);
            Assert.Same(owner, window.Owner);
            owner.Topmost = true;
            Assert.True(window.Topmost);
            SolidColorBrush background = new(Color.FromArgb(100, 80, 90, 100));
            window.ApplyAppearance(true, background, 0.45, true);
            Border frame = Assert.IsType<Border>(window.Content);
            Assert.Same(background, frame.Background);
            DockPanel foreground = Assert.IsType<DockPanel>(frame.Child);
            Assert.Equal(1, foreground.Opacity);
            Assert.Equal(0.45, Assert.IsType<TextContrastEffect>(foreground.Effect).ForegroundOpacity);
            window.ApplyAppearance(false, Brushes.Transparent, 0.6, false);
            Assert.Null(foreground.Effect);
            Assert.Equal(0.6, foreground.Opacity);
            Assert.Equal(1, feed.Opacity);
            window.Dismiss();
            Assert.Null(feed.Parent);
        }
        finally
        {
            window.Dismiss();
            owner.Close();
        }
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CloseRequestsDockingAfterClosingReturnsUnlessAlreadyDismissed(bool dismissFirst)
    {
        Window? owner = null;
        FloatingFeedWindow? window = null;
        int requests = 0, closed = 0, moved = 0;
        try
        {
            await host.RunAsync(() =>
            {
                owner = CreateOwner();
                window = new FloatingFeedWindow(owner, new FloatingPane(FeedGroup.Gift, 20, 40), new Grid(), "礼物");
                new WindowInteropHelper(window).EnsureHandle();
                window.DockRequested += () =>
                {
                    requests++;
                    window.Dismiss();
                };
                window.Closed += (_, _) => closed++;
                window.BoundsChanged += _ => moved++;
                window.Left += 5;
                window.Close();
                Assert.Equal(0, requests);
                Assert.Equal(0, closed);
                if (dismissFirst)
                {
                    window.Dismiss();
                }
            });
            await host.RunAsync(() =>
            {
                Assert.Equal(dismissFirst ? 0 : 1, requests);
                Assert.Equal(1, closed);
                Assert.Equal(0, moved);
            });
        }
        finally
        {
            await host.RunAsync(() =>
            {
                window?.Dismiss();
                owner?.Close();
            });
        }
    }
}
