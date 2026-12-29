namespace DanmakuLite.Desktop.Views.Tools;

// 只按当前句量高。旧句与当前句共享位移，不影响外层的工具条、提示和迷你窗口尺寸。
internal sealed class CaptionViewport : Panel
{
    private readonly TextBlock _current;
    private readonly TextBlock _previous = Ui.Text("");
    private readonly TranslateTransform _offset = new();
    private long? _number;
    private int _direction;
    private int _revision;
    private double _remaining;

    static CaptionViewport()
    {
        ClipToBoundsProperty.OverrideDefaultValue<CaptionViewport>(true);
        BackgroundProperty.OverrideDefaultValue<CaptionViewport>(Brushes.Transparent);
        VerticalAlignmentProperty.OverrideDefaultValue<CaptionViewport>(VerticalAlignment.Center);
    }

    internal CaptionViewport(TextBlock current)
    {
        _current = current;
        _current.RenderTransform = _previous.RenderTransform = _offset;
        _previous.IsVisible = _previous.IsHitTestVisible = false;
        Children.Add(_current);
        Children.Add(_previous);
        DetachedFromVisualTree += (_, _) => Reset();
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
        if (last == null || number == null || !IsEffectivelyVisible || Bounds.Height <= 0 || !Motion.Enabled(this))
        {
            return;
        }
        _direction = number.Value.CompareTo(last.Value);
        _previous.LineHeight = _current.LineHeight;
        _previous.MaxHeight = _current.MaxHeight;
        _previous.TextWrapping = _current.TextWrapping;
        _previous.Text = _current.Text;
        _previous.IsVisible = true;
        int revision = _revision;
        Motion.Run(this, 140, progress =>
        {
            if (progress >= 1)
            {
                Finish();
                return;
            }
            _remaining = 1 - progress;
            _offset.Y = _direction * Bounds.Height * _remaining;
        }, () => _revision == revision);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        _current.Measure(availableSize);
        if (_direction != 0)
        {
            _previous.Measure(availableSize);
        }
        return _current.DesiredSize;
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        _current.Arrange(new Rect(finalSize));
        if (_direction != 0)
        {
            // 译文到达时可能从一行变为两行，位移也要使用新高度。
            double distance = _direction * finalSize.Height;
            _offset.Y = distance * _remaining;
            _previous.Arrange(new Rect(new Point(0, -distance), finalSize));
        }
        return finalSize;
    }

    internal void Reset()
    {
        _number = null;
        Finish();
    }

    private void Finish()
    {
        _revision++;
        _direction = 0;
        _offset.Y = 0;
        _previous.IsVisible = false;
        _previous.Text = "";
    }
}
