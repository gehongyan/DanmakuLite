using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using DanmakuLite.Controls;
using DanmakuLite.Effects;
using DanmakuLite.Models.Layout;
using DanmakuLite.Tests.Views;
using DanmakuLite.Views;

namespace DanmakuLite.Tests.Effects;

[Collection(nameof(WpfCollection))]
public sealed class MotionTests(WpfTestHost host)
{
    [Fact]
    public Task RapidVisibilityChangesPreserveOpacityAndLayout() => host.RunAsync(() =>
    {
        using HwndSource source = new(new HwndSourceParameters("Motion") { WindowStyle = 0 });
        Grid root = new();
        Border notice = new() { Width = 96, Height = 26, Opacity = 0.86 };
        Border underline = new() { Width = 44, Height = 2 };
        Motion.SetReveal(notice, RevealKind.Fade);
        Motion.SetReveal(underline, RevealKind.Underline);
        root.Children.Add(notice);
        root.Children.Add(underline);
        source.RootVisual = root;

        for (int i = 0; i < 12; i++)
        {
            notice.Visibility = underline.Visibility = Visibility.Visible;
            root.Measure(new Size(150, 60));
            root.Arrange(new Rect(0, 0, 150, 60));
            Assert.Equal(new Size(96, 26), notice.RenderSize);
            Assert.Equal(new Size(44, 2), underline.RenderSize);
            Assert.Same(Transform.Identity, underline.LayoutTransform);
            notice.Visibility = underline.Visibility = Visibility.Hidden;
            Assert.Equal(0.86, notice.Opacity);
            Assert.True(underline.RenderTransform.Value.IsIdentity);
        }
    });

    [Fact]
    public Task OnlyTheSelectedTabIndicatorAnimatesNotItsLabelOrBadge() => host.RunAsync(() =>
    {
        ChatView view = new();
        view.Measure(new Size(460, 450));
        view.Arrange(new Rect(0, 0, 460, 450));
        view.UpdateLayout();
        MessageTab tab = view.Tabs[FeedGroup.SuperChat];
        Border marker = Assert.IsType<Border>(tab.Template.FindName("Under", tab));
        Border badge = Assert.IsType<Border>(tab.Template.FindName("Badge", tab));
        Assert.Equal(RevealKind.Underline, Motion.GetReveal(marker));
        Assert.Equal(RevealKind.None, Motion.GetReveal(tab));
        Assert.Equal(RevealKind.None, Motion.GetReveal(badge));
        Assert.Equal(Visibility.Hidden, marker.Visibility);
        tab.IsChecked = true;
        Assert.Equal(Visibility.Visible, marker.Visibility);
        Assert.False(marker.IsHitTestVisible);
    });
}
