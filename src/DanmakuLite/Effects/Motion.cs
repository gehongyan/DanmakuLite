using System.Windows.Media.Animation;

namespace DanmakuLite.Effects;

// 仅用于低频出现的控件。避免在消息、计数或字幕内容变更时逐条创建动画。
internal static class Motion
{
    private static readonly DoubleAnimation Fade = CreateAnimation(0.70, 110);
    private static readonly DoubleAnimation Underline = CreateAnimation(0.48, 145);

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
        bool play = args.NewValue is true && SystemParameters.ClientAreaAnimation
            && !SystemParameters.HighContrast && !SystemParameters.IsRemoteSession && RenderCapability.Tier > 0;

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
