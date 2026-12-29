using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using DanmakuLite.Controls;
using DanmakuLite.Effects;
using DanmakuLite.Models.Layout;
using DanmakuLite.Models.Settings;
using DanmakuLite.Tests.Views;
using DanmakuLite.Views;
using DanmakuLite.Views.Messages;

namespace DanmakuLite.Tests.Effects;

[Collection(nameof(WpfCollection))]
public sealed class MotionTests(WpfTestHost host)
{
    [Fact]
    public Task ReadSlideReversesFromItsCurrentPositionAndStopsWhenDisabled() => host.RunTaskAsync(async () =>
    {
        ReadBody body = new() { Content = "已读行" };
        Window window = new()
        {
            Width = 220,
            Height = 80,
            ShowInTaskbar = false,
            ShowActivated = false,
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = -18000,
            Top = -18000,
            Content = body
        };
        try
        {
            Motion.SetMode(window, AnimationMode.Always);
            window.Show();
            TranslateTransform offset = Assert.IsType<TranslateTransform>(body.RenderTransform);
            List<double> positions = [];
            offset.Changed += (_, _) => positions.Add(offset.X);
            body.IsRead = true;
            Assert.True(offset.HasAnimatedProperties);
            await Task.Delay(220);
            Assert.Contains(positions, x => x is > -7 and < 0);
            Assert.Equal(-7, offset.X);
            positions.Clear();
            body.IsRead = false;
            Assert.True(offset.HasAnimatedProperties);
            await Task.Delay(220);
            Assert.Contains(positions, x => x is > -7 and < 0);
            Assert.Equal(0, offset.X);
            body.IsRead = true;
            Motion.SetMode(window, AnimationMode.Off);
            Assert.False(offset.HasAnimatedProperties);
            Assert.Equal(-7, offset.X);
            Motion.SetMode(window, AnimationMode.Always);
            body.IsRead = false;
            Assert.True(offset.HasAnimatedProperties);
            body.IsRead = true;
            body.IsRead = false;
            Motion.SetMode(window, AnimationMode.Off);
            Assert.False(offset.HasAnimatedProperties);
            Assert.Equal(0, offset.X);
        }
        finally
        {
            window.Close();
        }
    });

    [Fact]
    public Task TheWindowPolicyControlsAllTransitionsAndCancelsActiveEffects() => host.RunAsync(() =>
    {
        using HwndSource window = new(new HwndSourceParameters("Motion policy") { WindowStyle = 0 });
        Grid root = new();
        Border notice = new() { Width = 105, Height = 25, Opacity = 0.88 };
        Border marker = new() { Width = 52, Height = 3 };
        Border toolbar = new() { Width = 192, Height = 32 };
        Motion.SetReveal(notice, RevealKind.Fade);
        Motion.SetReveal(marker, RevealKind.Underline);
        root.Children.Add(notice);
        root.Children.Add(marker);
        root.Children.Add(toolbar);
        Assert.Equal(AnimationMode.Automatic, Motion.GetMode(root));
        Assert.Equal(Motion.CanAnimate, Motion.IsEnabledFor(marker));

        Motion.SetMode(root, AnimationMode.Always);
        window.RootVisual = root;
        root.Measure(new Size(320, 240));
        root.Arrange(new Rect(0, 0, 320, 240));
        Motion.RevealFromRight(toolbar, 80);
        Assert.True(Motion.IsEnabledFor(notice));
        Assert.True(notice.HasAnimatedProperties);
        Assert.True(marker.RenderTransform.HasAnimatedProperties);
        Assert.NotNull(toolbar.Clip);

        Motion.SetMode(root, AnimationMode.Off);
        Assert.False(Motion.IsEnabledFor(notice));
        Assert.False(notice.HasAnimatedProperties);
        Assert.Equal(0.88, notice.Opacity);
        Assert.True(marker.RenderTransform.Value.IsIdentity);
        Assert.Null(toolbar.Clip);
        Motion.RevealFromRight(toolbar, 80);
        Assert.Null(toolbar.Clip);
        Motion.SetMode(root, AnimationMode.Automatic);
        Assert.Equal(Motion.CanAnimate, Motion.IsEnabledFor(notice));
    });

    [Fact]
    public Task HandleFeedbackKeepsItsHitAreaAndReflectsTheLatestStateWhenAnimationsStop() => host.RunAsync(() =>
    {
        using HwndSource source = new(new HwndSourceParameters("Handle feedback") { WindowStyle = 0 });
        Border dot = new() { Width = 14, Height = 14, RenderTransformOrigin = new Point(0.5, 0.5) };
        Border track = new() { Width = 34, Height = 20, Child = dot };
        Motion.SetMode(track, AnimationMode.Always);
        source.RootVisual = track;
        track.Measure(new Size(34, 20));
        track.Arrange(new Rect(0, 0, 34, 20));
        Assert.Equal(1, Motion.GetFeedbackScale(dot));
        Motion.SetFeedbackScale(dot, 1.14);
        ScaleTransform scale = Assert.IsType<ScaleTransform>(dot.RenderTransform);
        Assert.True(scale.HasAnimatedProperties);
        for (int i = 0; i < 10; i++)
        {
            Motion.SetFeedbackScale(dot, i % 2 == 0 ? 1.14 : 0.8);
        }
        Motion.SetMode(track, AnimationMode.Off);
        Assert.Same(scale, dot.RenderTransform);
        Assert.False(scale.HasAnimatedProperties);
        Assert.Equal(0.8, scale.ScaleX);
        Assert.Equal(scale.ScaleX, scale.ScaleY);
        Assert.True(track.IsMeasureValid);
        Assert.Equal(new Size(34, 20), track.RenderSize);
        Assert.Equal(new Size(14, 14), dot.RenderSize);

        dot.ClearValue(Motion.FeedbackScaleProperty);
        Assert.True(scale.Value.IsIdentity);
        Assert.False(scale.HasAnimatedProperties);
        Motion.SetMode(track, AnimationMode.Automatic);
        Motion.SetFeedbackScale(dot, 1.14);
        Assert.Equal(Motion.CanAnimate, scale.HasAnimatedProperties);
        Motion.SetMode(track, AnimationMode.Always);
        track.IsEnabled = false;
        Motion.SetFeedbackScale(dot, 1);
        Assert.False(scale.HasAnimatedProperties);
        Assert.True(scale.Value.IsIdentity);
    });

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
