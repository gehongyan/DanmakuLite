using System.Windows.Media.Animation;
using DanmakuLite.Effects;

namespace DanmakuLite.Views.Captions;

// 只按当前句量高。上一句在裁剪区外紧挨当前句，两行共享一次平移，不移动操作按钮。
internal sealed class CaptionViewport : Panel
{
    private readonly TranslateTransform _offset = new();
    private readonly TextBlock _previous = new() { IsHitTestVisible = false, Visibility = Visibility.Collapsed };
    private AnimationClock? _clock;
    private long? _number;
    private int _direction;
    private TextBlock Current => (TextBlock)Children[0];

    static CaptionViewport() => Motion.ModeProperty.OverrideMetadata(typeof(CaptionViewport),
        new FrameworkPropertyMetadata((target, _) =>
        {
            if (!Motion.IsEnabledFor(target))
            {
                ((CaptionViewport)target).Finish();
            }
        }));

    public CaptionViewport()
    {
        IsVisibleChanged += (_, _) =>
        {
            if (!IsVisible)
            {
                _number = null;
                Finish();
            }
        };
    }

    internal void Advance(long? number)
    {
        long? last = _number;
        _number = number;
        if (number == last)
        {
            return;
        }

        Finish();
        if (last == null || number == null || !IsVisible || ActualHeight <= 0 || !Motion.IsEnabledFor(this))
        {
            return;
        }
        if (Children.Count == 1)
        {
            Current.RenderTransform = _previous.RenderTransform = _offset;
            Children.Add(_previous);
        }
        _direction = number.Value.CompareTo(last.Value);
        _previous.LineHeight = Current.LineHeight;
        _previous.MaxHeight = Current.MaxHeight;
        _previous.TextWrapping = Current.TextWrapping;
        _previous.TextTrimming = Current.TextTrimming;
        _previous.Foreground = Current.Foreground;
        _previous.Text = Current.Text;
        _previous.Visibility = Visibility.Visible;
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        Current.Measure(availableSize);
        if (_direction != 0)
        {
            _previous.Measure(availableSize);
        }
        return Current.DesiredSize;
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        Current.Arrange(new Rect(finalSize));
        if (_direction != 0)
        {
            double distance = _direction * finalSize.Height;
            _previous.Arrange(new Rect(new Point(0, -distance), finalSize));
            if (_clock == null)
            {
                _clock = Motion.CreateAnimation(distance, 140).CreateClock();
                _clock.Completed += Completed;
                _offset.ApplyAnimationClock(TranslateTransform.YProperty, _clock);
            }
        }
        return finalSize;
    }

    private void Completed(object? sender, EventArgs e) => Finish();

    private void Finish()
    {
        if (_clock != null)
        {
            _clock.Completed -= Completed;
            _offset.ApplyAnimationClock(TranslateTransform.YProperty, null);
            _clock = null;
        }
        _direction = 0;
        _previous.Visibility = Visibility.Collapsed;
        _previous.Text = "";
    }
}
