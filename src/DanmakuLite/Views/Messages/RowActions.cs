using DanmakuLite.Effects;
using DanmakuLite.Presentation;

namespace DanmakuLite.Views.Messages;

// 与正文叠放在同一个 Grid 中。悬停只改变绘制和命中，不改变按钮或正文的测量结果。
internal sealed class RowActions : StackPanel
{
    private static readonly DependencyProperty OutlineProperty = Border.BorderBrushProperty.AddOwner(
        typeof(RowActions),
        new FrameworkPropertyMetadata(Brushes.Transparent, FrameworkPropertyMetadataOptions.AffectsRender));

    private readonly TranslateTransform _slide = new(MessageMetrics.ActionSlide, 0);

    static RowActions() => Motion.ModeProperty.OverrideMetadata(typeof(RowActions),
        new FrameworkPropertyMetadata((target, _) =>
        {
            if (!Motion.IsEnabledFor(target))
            {
                ((RowActions)target).StopMotion();
            }
        }));

    public RowActions()
    {
        Orientation = Orientation.Horizontal;
        HorizontalAlignment = HorizontalAlignment.Right;
        VerticalAlignment = VerticalAlignment.Center;
        Margin = new Thickness(0, 0, 4, 0);
        SetResourceReference(BackgroundProperty, "Panel");
        SetResourceReference(OutlineProperty, "FrameLine");
        RenderTransform = _slide;
        Opacity = 0;
        IsHitTestVisible = false;
        IsVisibleChanged += (_, _) => Reset();
        DataContextChanged += (_, _) => Reset();
    }

    protected override void OnRender(DrawingContext context)
    {
        if (ActualWidth < 2 || ActualHeight < 2)
        {
            return;
        }
        Brush stroke = (Brush)GetValue(OutlineProperty);
        Rect bounds = new(0.5, 0.5, ActualWidth - 1, ActualHeight - 1);
        context.DrawRoundedRectangle(Background, new Pen(stroke, 1), bounds, 9, 9);
        if (InternalChildren.Count == 2 && InternalChildren[0].Visibility == Visibility.Visible
            && InternalChildren[1].Visibility == Visibility.Visible)
        {
            double x = InternalChildren[0].RenderSize.Width;
            context.DrawRectangle(stroke, null, new Rect(x - 0.5, (ActualHeight - 14) / 2, 1, 14));
        }
    }

    protected override void OnVisualParentChanged(DependencyObject oldParent)
    {
        if (oldParent is UIElement previous)
        {
            previous.MouseEnter -= Enter;
            previous.MouseLeave -= Leave;
        }
        base.OnVisualParentChanged(oldParent);
        if (VisualParent is UIElement owner)
        {
            owner.MouseEnter += Enter;
            owner.MouseLeave += Leave;
        }
        Reset();
    }

    private void Enter(object sender, MouseEventArgs e) => Reveal(true);
    private void Leave(object sender, MouseEventArgs e) => Reveal(false);

    private void Reset() => Reveal(VisualParent is UIElement { IsMouseOver: true }, animate: false);

    private void Reveal(bool show, bool animate = true)
    {
        double opacity = Opacity;
        double left = _slide.X;
        StopMotion();
        IsHitTestVisible = show;
        Opacity = show ? 1 : 0;
        _slide.X = show ? 0 : MessageMetrics.ActionSlide;
        if (animate && IsVisible && IsLoaded && opacity != Opacity && Motion.IsEnabledFor(this))
        {
            BeginAnimation(OpacityProperty, Motion.CreateAnimation(opacity, MessageMetrics.TransitionMilliseconds));
            _slide.BeginAnimation(TranslateTransform.XProperty,
                Motion.CreateAnimation(left, MessageMetrics.TransitionMilliseconds));
        }
    }

    private void StopMotion()
    {
        if (HasAnimatedProperties)
        {
            BeginAnimation(OpacityProperty, null);
        }
        if (_slide.HasAnimatedProperties)
        {
            _slide.BeginAnimation(TranslateTransform.XProperty, null);
        }
    }
}
