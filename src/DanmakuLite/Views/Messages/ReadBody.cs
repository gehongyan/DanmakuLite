using System.Windows.Media.Animation;
using DanmakuLite.Effects;

namespace DanmakuLite.Views.Messages;

// 始终按有竖线时的宽度排版。已读后只平移正文，长消息不重新换行，右侧按钮也不会移动。
internal sealed class ReadBody : ContentPresenter
{
    private const double PendingInset = 7;
    private static readonly DoubleAnimation SlideLeft = Motion.CreateAnimation(0, 110);
    private static readonly DoubleAnimation SlideRight = Motion.CreateAnimation(-PendingInset, 110);
    private readonly TranslateTransform _offset = new();

    public static readonly DependencyProperty IsReadProperty = DependencyProperty.Register(
        nameof(IsRead), typeof(bool), typeof(ReadBody),
        new PropertyMetadata(false, (target, _) => ((ReadBody)target).Align()));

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
                ((ReadBody)target).StopSlide();
            }
        }));

    public ReadBody()
    {
        RenderTransform = _offset;
        DataContextChanged += (_, _) => StopSlide();
        IsVisibleChanged += (_, _) => StopSlide();
    }

    private void Align()
    {
        // 连点撤销时从屏幕上的实际位置折返，避免先跳到上一次动画的终点。
        double start = _offset.X;
        double target = IsRead ? -PendingInset : 0;
        StopSlide();
        _offset.X = target;
        if (start != target && IsVisible && IsLoaded && Motion.IsEnabledFor(this))
        {
            DoubleAnimation slide = start switch
            {
                0 => SlideLeft,
                -PendingInset => SlideRight,
                _ => Motion.CreateAnimation(start, 110)
            };
            _offset.BeginAnimation(TranslateTransform.XProperty, slide);
        }
    }

    private void StopSlide()
    {
        if (_offset.HasAnimatedProperties)
        {
            _offset.BeginAnimation(TranslateTransform.XProperty, null);
        }
    }
}
