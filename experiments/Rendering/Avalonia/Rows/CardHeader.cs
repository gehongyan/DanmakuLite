using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using DanmakuLite.Bilibili.Messages;

namespace RenderLab.AvaloniaApp;

// 只负责测量、排列普通控件。窄卡片沿用 WPF 的金额与发送者分行规则。
internal sealed class CardHeader : Panel
{
    private const double Gap = 6;
    private readonly MessageInlines _sender;
    private readonly TextBlock _price = new() { FontWeight = FontWeight.SemiBold };
    private readonly TextBlock? _count;
    private readonly Border? _label;
    private readonly Control _amount;
    private bool _wrapped;

    internal CardHeader(MessageKind kind)
    {
        _sender = new MessageInlines(kind);
        if (kind == MessageKind.Gift)
        {
            _count = new TextBlock
            {
                Margin = new Thickness(6, 0, 0, 0),
                FontWeight = FontWeight.SemiBold,
                Foreground = ControlPalette.Mint
            };
            _price.Margin = new Thickness(7, 0, 0, 0);
            _price.Foreground = ControlPalette.Ink;
            _amount = new WrapPanel { Children = { _count, _price } };
        }
        else
        {
            _price.Foreground = ControlPalette.Gold;
            _amount = _price;
            _label = new Border
            {
                Background = ControlPalette.Gold,
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(5, 1),
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock
                {
                    Text = "SC",
                    FontSize = 11,
                    FontWeight = FontWeight.Bold,
                    Foreground = ControlPalette.OnGold
                }
            };
            Children.Add(_label);
        }

        Children.Add(_sender);
        Children.Add(_amount);
    }

    internal void Update(LiveMessage message)
    {
        _sender.Update(message);
        if (_count != null)
        {
            _count.Text = $"× {message.Count}";
            _price.IsVisible = message.Price > 0;
            _price.Text = $"¥ {message.Price:0.###}";
        }
        else
        {
            _price.Text = $"¥ {message.Price:0.##}";
        }
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        double width = availableSize.Width;
        Size limit = new(width, double.PositiveInfinity);
        if (_label == null)
        {
            _wrapped = width < 200;
            _amount.Measure(new Size(Math.Min(width, _wrapped ? 222 : 112), limit.Height));
            double left = _wrapped ? width : Math.Max(0, width - _amount.DesiredSize.Width);
            _sender.Measure(new Size(left, limit.Height));
            double giftHeight = _wrapped
                ? _sender.DesiredSize.Height + _amount.DesiredSize.Height
                : Math.Max(_sender.DesiredSize.Height, _amount.DesiredSize.Height);
            return new Size(Math.Min(width, _sender.DesiredSize.Width + _amount.DesiredSize.Width), giftHeight);
        }

        _label.Measure(limit);
        _sender.Measure(limit);
        _price.Measure(limit);
        double total = _label.DesiredSize.Width + _sender.DesiredSize.Width + _price.DesiredSize.Width + 2 * Gap;
        _wrapped = total > width;
        double row = Math.Max(_label.DesiredSize.Height, _price.DesiredSize.Height);
        double height = _wrapped ? row + 3 + _sender.DesiredSize.Height : Math.Max(row, _sender.DesiredSize.Height);
        return new Size(Math.Min(width, total), height + 4);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        double amountLeft = Math.Max(0, finalSize.Width - _amount.DesiredSize.Width);
        if (_label == null)
        {
            _sender.Arrange(new Rect(0, 0, _wrapped ? finalSize.Width : amountLeft, _sender.DesiredSize.Height));
            Point origin = new(amountLeft, _wrapped ? _sender.DesiredSize.Height : 0);
            _amount.Arrange(new Rect(origin, _amount.DesiredSize));
            return finalSize;
        }

        double row = Math.Max(_label.DesiredSize.Height, _price.DesiredSize.Height);
        if (!_wrapped)
        {
            row = Math.Max(row, _sender.DesiredSize.Height);
        }

        _label.Arrange(new Rect(0, 0, _label.DesiredSize.Width, row));
        _price.Arrange(new Rect(amountLeft, (row - _price.DesiredSize.Height) / 2,
            _price.DesiredSize.Width, _price.DesiredSize.Height));
        Point senderOrigin = _wrapped
            ? new Point(0, row + 3)
            : new Point(_label.DesiredSize.Width + Gap, (row - _sender.DesiredSize.Height) / 2);
        _sender.Arrange(new Rect(senderOrigin, _sender.DesiredSize));
        return finalSize;
    }
}
