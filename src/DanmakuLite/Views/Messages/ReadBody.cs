using System.Windows.Media.Animation;
using DanmakuLite.Effects;
using DanmakuLite.Presentation;

namespace DanmakuLite.Views.Messages;

// 只在读状态改变时调整左边距，卡片、金额和操作区的右边界始终由父级决定。
internal sealed class ReadBody : ContentPresenter
{
    private static readonly DependencyProperty InsetProperty = DependencyProperty.Register(
        "Inset", typeof(double), typeof(ReadBody), new PropertyMetadata(MessageMetrics.PendingInset,
            (target, change) =>
            {
                double left = Math.Round((double)change.NewValue);
                ((ReadBody)target).Margin = new Thickness(left, 0, 0, 0);
            }));

    public static readonly DependencyProperty IsReadProperty = DependencyProperty.Register(
        nameof(IsRead), typeof(bool), typeof(ReadBody),
        new PropertyMetadata(false, (target, _) => ((ReadBody)target).Align()));

    internal AnimationClock? Transition { get; private set; }

    public bool IsRead
    {
        get => (bool)GetValue(IsReadProperty);
        set => SetValue(IsReadProperty, value);
    }

    static ReadBody() => Motion.ModeProperty.OverrideMetadata(typeof(ReadBody),
        new FrameworkPropertyMetadata((target, _) =>
        {
            if (!Motion.IsEnabledFor(target))
            {
                ((ReadBody)target).StopMotion();
            }
        }));

    public ReadBody()
    {
        Margin = new Thickness(MessageMetrics.PendingInset, 0, 0, 0);
        DataContextChanged += (_, _) => StopMotion();
        IsVisibleChanged += (_, _) => StopMotion();
    }

    private void Align()
    {
        double start = Margin.Left;
        double target = IsRead ? 0 : MessageMetrics.PendingInset;
        StopMotion();
        SetValue(InsetProperty, target);
        // 批量已读时其余行直接应用最终布局，只有正在操作的行需要过渡。
        if (start != target && IsVisible && IsLoaded && Motion.IsEnabledFor(this)
            && VisualParent is not Grid { IsMouseOver: false })
        {
            Transition = Motion.CreateAnimation(start, MessageMetrics.TransitionMilliseconds).CreateClock();
            Transition.Completed += Completed;
            ApplyAnimationClock(InsetProperty, Transition);
        }
    }

    private void Completed(object? sender, EventArgs e) => StopMotion();

    private void StopMotion()
    {
        if (Transition != null)
        {
            Transition.Completed -= Completed;
            ApplyAnimationClock(InsetProperty, null);
            Transition = null;
        }
    }
}
