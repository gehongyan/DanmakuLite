using System.Windows.Media.Animation;

namespace DanmakuLite.Effects;

// 仅用于低频出现的控件。避免在消息、计数或字幕内容变更时逐条创建动画。
internal static class Motion
{
    private static readonly DoubleAnimation Fade = CreateAnimation(0.70, 110);
    private static readonly DoubleAnimation Underline = CreateAnimation(0.48, 145);

    internal static bool CanAnimate => SystemParameters.ClientAreaAnimation && !SystemParameters.HighContrast
        && !SystemParameters.IsRemoteSession && RenderCapability.Tier > 0;

    internal static void RevealFromRight(FrameworkElement target, double visibleWidth)
    {
        double width = target.ActualWidth;
        double height = target.ActualHeight;
        if (!CanAnimate || width <= visibleWidth || height <= 0)
        {
            return;
        }

        // 裁剪边界和标题的透明度蒙版共用位移。首帧只露出常显按钮。
        TranslateTransform edge = new(width - visibleWidth, 0);
        RectangleGeometry clip = new(new Rect(0, 0, width, height)) { Transform = edge };
        DoubleAnimation reveal = new()
        {
            From = edge.X,
            To = 0,
            Duration = TimeSpan.FromMilliseconds(120),
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
        };
        Timeline.SetDesiredFrameRate(reveal, 30);
        reveal.Completed += (_, _) =>
        {
            edge.X = 0;
            edge.BeginAnimation(TranslateTransform.XProperty, null);
            if (target.Clip == clip)
            {
                target.Clip = null;
            }
        };
        target.Clip = clip;
        edge.BeginAnimation(TranslateTransform.XProperty, reveal);
    }

    public static readonly DependencyProperty RevealProperty = DependencyProperty.RegisterAttached(
        "Reveal",
        typeof(RevealKind),
        typeof(Motion),
        new PropertyMetadata(RevealKind.None, OnRevealChanged));

    public static RevealKind GetReveal(DependencyObject element) =>
        (RevealKind)element.GetValue(RevealProperty);

    public static void SetReveal(DependencyObject element, RevealKind value) =>
        element.SetValue(RevealProperty, value);

    private static DoubleAnimation CreateAnimation(double from, int milliseconds)
    {
        DoubleAnimation animation = new()
        {
            From = from,
            Duration = TimeSpan.FromMilliseconds(milliseconds),
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut },
            FillBehavior = FillBehavior.Stop
        };
        Timeline.SetDesiredFrameRate(animation, 30);
        animation.Freeze();
        return animation;
    }

    private static void OnRevealChanged(DependencyObject target, DependencyPropertyChangedEventArgs args)
    {
        if (target is not FrameworkElement element)
        {
            return;
        }

        if (args.OldValue is not RevealKind.None)
        {
            element.IsVisibleChanged -= OnVisibilityChanged;
        }

        if (args.NewValue is not RevealKind.None)
        {
            element.IsVisibleChanged += OnVisibilityChanged;
        }
    }

    private static void OnVisibilityChanged(object sender, DependencyPropertyChangedEventArgs args)
    {
        FrameworkElement element = (FrameworkElement)sender;
        bool play = args.NewValue is true && CanAnimate;

        if (GetReveal(element) == RevealKind.Underline)
        {
            if (element.RenderTransform is not ScaleTransform { IsFrozen: false } scale)
            {
                if (!play)
                {
                    return;
                }

                element.RenderTransform = scale = new ScaleTransform();
            }

            scale.BeginAnimation(ScaleTransform.ScaleXProperty, play ? Underline : null);
            return;
        }

        element.BeginAnimation(UIElement.OpacityProperty, play ? Fade : null);
    }
}
