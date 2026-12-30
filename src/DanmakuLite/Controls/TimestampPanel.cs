using DanmakuLite.Presentation;
using DanmakuLite.ViewModels;

namespace DanmakuLite.Controls;

// 时间是独立的窄列。正文换行时后续行仍从同一列开始，表情放大时跟随首行的文字中心。
internal sealed class TimestampPanel : Panel
{
    public static readonly DependencyProperty ShowChatBubbleProperty = DependencyProperty.Register(
        nameof(ShowChatBubble), typeof(bool), typeof(TimestampPanel),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsMeasure));

    public bool ShowChatBubble
    {
        get => (bool)GetValue(ShowChatBubbleProperty);
        set => SetValue(ShowChatBubbleProperty, value);
    }

    private ChatBubble? _bubble;
    private TextBlock Time => (TextBlock)InternalChildren[0];
    private UIElement Body => InternalChildren[1];
    private bool _stacked;
    private double _indent;
    private double _corner;

    public TimestampPanel()
    {
        DataContextChanged += static (sender, _) =>
        {
            TimestampPanel panel = (TimestampPanel)sender;
            if (panel.ShowChatBubble || panel._bubble != null)
            {
                panel.InvalidateMeasure();
            }
        };
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        if (ShowChatBubble || _bubble != null)
        {
            UpdateBubble();
        }
        _corner = _bubble?.Art.CornerInset ?? 0;
        double space = Math.Max(0, availableSize.Width - _corner);
        Time.Measure(new Size(space, double.PositiveInfinity));
        double timeWidth = Time.DesiredSize.Width;
        bool both = timeWidth > 0 && Body.Visibility != Visibility.Collapsed;
        _indent = both ? timeWidth + MessageMetrics.TimeGap : 0;
        _stacked = both && space - _indent < MessageMetrics.MinimumBodyWidth;
        if (_stacked)
        {
            _indent = 0;
        }
        Body.Measure(new Size(Math.Max(0, space - _indent), double.PositiveInfinity));

        double width = Math.Max(timeWidth, _indent + Body.DesiredSize.Width) + _corner;
        double height = _stacked
            ? Time.DesiredSize.Height + MessageMetrics.TimeLineGap + Body.DesiredSize.Height
            : Math.Max(Time.DesiredSize.Height, Body.DesiredSize.Height);
        _bubble?.Measure(new Size(width, height));
        return new Size(width, height);
    }

    // 底纹在时间与正文下方绘制，不参与文字测量。没有装扮的消息不额外创建图片控件。
    private void UpdateBubble()
    {
        ChatLine? line = DataContext as ChatLine;
        BubbleStyle? art = ShowChatBubble ? BubbleStyle.Resolve(line?.Decoration) : null;
        if (_bubble?.Art != art)
        {
            if (_bubble != null)
            {
                Children.Remove(_bubble);
            }
            _bubble = art is { } style ? new ChatBubble(style) : null;
            if (_bubble != null)
            {
                Children.Add(_bubble);
            }
        }
        if (_bubble != null)
        {
            _bubble.Opacity = line is { CanMarkRead: true, IsMarkedRead: false } ? BubbleStyle.PendingOpacity : 1;
        }
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        _bubble?.Arrange(new Rect(-2, -2, finalSize.Width + 4, finalSize.Height + 4));
        double top = _stacked ? Time.DesiredSize.Height + MessageMetrics.TimeLineGap : 0;
        double height = Body.DesiredSize.Height;
        double bodyY = top + Math.Max(0, finalSize.Height - top - height) / 2;
        Body.Arrange(new Rect(_indent, bodyY, Math.Max(0, finalSize.Width - _indent - _corner), height));
        if (Time.Visibility == Visibility.Collapsed)
        {
            return finalSize;
        }

        double center = Body switch
        {
            ChatBody chat => chat.FirstLineCenter,
            MessageText message => message.FirstLineCenter,
            _ => height / 2
        };
        double y = _stacked ? 0 : Math.Max(0, bodyY + center - Time.DesiredSize.Height / 2);
        Time.Arrange(new Rect(new Point(0, y), Time.DesiredSize));
        return finalSize;
    }
}
