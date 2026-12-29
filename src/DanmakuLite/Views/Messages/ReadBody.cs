using System.Windows.Media.Animation;
using DanmakuLite.Effects;

namespace DanmakuLite.Views.Messages;

// 始终按有竖线时的宽度排版。已读后只平移正文，长消息不重新换行，右侧按钮也不会移动。
internal sealed class ReadBody : ContentPresenter
{
    private const double PendingInset = 7;
    private static readonly DoubleAnimation Slide = Motion.CreateAnimation(0, 110);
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
        StopSlide();
        _offset.X = IsRead ? -PendingInset : 0;
        if (IsRead && IsVisible && IsLoaded && Motion.IsEnabledFor(this))
        {
            _offset.BeginAnimation(TranslateTransform.XProperty, Slide);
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
