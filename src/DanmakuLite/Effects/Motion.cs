using System.Windows.Media.Animation;
using DanmakuLite.Models.Settings;

namespace DanmakuLite.Effects;

// 窗口下的控件共用动画策略。淡入和下划线仅用于低频出现的控件，消息滚动按栏调度。
internal static class Motion
{
    private static readonly DoubleAnimation Fade = CreateAnimation(0.70, 110);
    private static readonly DoubleAnimation Underline = CreateAnimation(0.48, 145);

    internal static bool CanAnimate => SystemParameters.ClientAreaAnimation && !SystemParameters.HighContrast
        && !SystemParameters.IsRemoteSession && RenderCapability.Tier > 0;

    internal static readonly DependencyProperty ModeProperty = DependencyProperty.RegisterAttached(
        "Mode",
        typeof(AnimationMode),
        typeof(Motion),
        new FrameworkPropertyMetadata(AnimationMode.Automatic, FrameworkPropertyMetadataOptions.Inherits, ModeChanged));

    private static readonly DependencyProperty ActiveClipProperty = DependencyProperty.RegisterAttached(
        "ActiveClip", typeof(RectangleGeometry), typeof(Motion));

    private static readonly DependencyProperty ActiveScaleProperty = DependencyProperty.RegisterAttached(
        "ActiveScale", typeof(ScaleTransform), typeof(Motion));

    public static readonly DependencyProperty FeedbackScaleProperty = DependencyProperty.RegisterAttached(
        "FeedbackScale", typeof(double), typeof(Motion), new PropertyMetadata(1d, FeedbackScaleChanged));

    public static double GetFeedbackScale(DependencyObject target) => (double)target.GetValue(FeedbackScaleProperty);

    public static void SetFeedbackScale(DependencyObject target, double value) =>
        target.SetValue(FeedbackScaleProperty, value);

    internal static void SetMode(DependencyObject target, AnimationMode mode) => target.SetValue(ModeProperty, mode);

    internal static AnimationMode GetMode(DependencyObject target) => (AnimationMode)target.GetValue(ModeProperty);

    internal static bool IsEnabledFor(DependencyObject target) => GetMode(target) switch
    {
        AnimationMode.Off => false,
        AnimationMode.Always => true,
        _ => CanAnimate
    };

    private static void ModeChanged(DependencyObject target, DependencyPropertyChangedEventArgs args)
    {
        if (target is not FrameworkElement element || args.NewValue is AnimationMode.Always)
        {
            return;
        }
        if (GetReveal(element) != RevealKind.None && !IsEnabledFor(element))
        {
            ApplyReveal(element, false);
        }
        if (element.ReadLocalValue(ActiveClipProperty) is RectangleGeometry clip && !IsEnabledFor(element))
        {
            FinishReveal(element, clip);
        }
        if (element.ReadLocalValue(ActiveScaleProperty) is ScaleTransform scale && !IsEnabledFor(element))
        {
            AnimateScale(scale, null);
        }
    }

    // 仅缩放开关圆点、滑块等装饰图形。文字、外层命中范围和布局尺寸保持不变。
    private static void FeedbackScaleChanged(DependencyObject target, DependencyPropertyChangedEventArgs args)
    {
        if (target is not FrameworkElement element)
        {
            return;
        }

        if (element.ReadLocalValue(ActiveScaleProperty) is not ScaleTransform scale)
        {
            scale = new ScaleTransform();
            element.RenderTransform = scale;
            element.SetValue(ActiveScaleProperty, scale);
        }

        double current = scale.ScaleX;
        double next = (double)args.NewValue;
        scale.ScaleX = scale.ScaleY = next;
        bool animate = element.IsVisible && element.IsEnabled && IsEnabledFor(element) && current != next;
        AnimateScale(scale, animate ? CreateAnimation(current, next < current ? 70 : 100) : null);
    }

    private static void AnimateScale(ScaleTransform scale, DoubleAnimation? animation)
    {
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, animation);
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, animation);
    }

    internal static void RevealFromRight(FrameworkElement target, double visibleWidth)
    {
        double width = target.ActualWidth;
        double height = target.ActualHeight;
        if (!IsEnabledFor(target) || width <= visibleWidth || height <= 0)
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
        reveal.Completed += (_, _) => FinishReveal(target, clip);
        target.SetValue(ActiveClipProperty, clip);
        target.Clip = clip;
        edge.BeginAnimation(TranslateTransform.XProperty, reveal);
    }

    private static void FinishReveal(FrameworkElement target, RectangleGeometry clip)
    {
        if (clip.Transform is TranslateTransform edge)
        {
            edge.X = 0;
            edge.BeginAnimation(TranslateTransform.XProperty, null);
        }
        if (target.Clip == clip)
        {
            target.Clip = null;
        }
        if (target.ReadLocalValue(ActiveClipProperty) == clip)
        {
            target.ClearValue(ActiveClipProperty);
        }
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

    internal static DoubleAnimation CreateAnimation(double from, int milliseconds)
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
        ApplyReveal(element, args.NewValue is true && IsEnabledFor(element));
    }

    private static void ApplyReveal(FrameworkElement element, bool play)
    {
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
