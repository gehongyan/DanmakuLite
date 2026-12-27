namespace DanmakuLite.Controls;

// 标签、发送者、金额优先排在一行。宽度不够时，发送者独占完整的下一行。
internal sealed class SuperChatHeader : Panel
{
    private const double Gap = 6;
    private const double LineGap = 3;
    private UIElement Label => InternalChildren[0];
    private UIElement Sender => InternalChildren[1];
    private UIElement Price => InternalChildren[2];
    private bool _wrapSender;
    private bool _wrapPrice;

    protected override Size MeasureOverride(Size available)
    {
        Size limit = new(available.Width, double.PositiveInfinity);
        Label.Measure(limit);
        Price.Measure(limit);
        Sender.Measure(limit);
        double label = Label.DesiredSize.Width;
        double price = Price.DesiredSize.Width;
        double sender = Sender.DesiredSize.Width;
        double first = label + price + (label > 0 && price > 0 ? Gap : 0);
        double total = first + sender + (first > 0 && sender > 0 ? Gap : 0);
        _wrapPrice = first > available.Width;
        _wrapSender = sender > 0 && total > available.Width;

        double height = _wrapPrice
            ? Label.DesiredSize.Height + LineGap + Price.DesiredSize.Height
            : Math.Max(Label.DesiredSize.Height, Price.DesiredSize.Height);
        height = _wrapSender
            ? height + LineGap + Sender.DesiredSize.Height
            : Math.Max(height, Sender.DesiredSize.Height);
        return new Size(Math.Min(available.Width, total), height > 0 ? height + 4 : 0);
    }

    protected override Size ArrangeOverride(Size final)
    {
        double row = Math.Max(Label.DesiredSize.Height, Price.DesiredSize.Height);
        if (!_wrapSender)
        {
            row = Math.Max(row, Sender.DesiredSize.Height);
        }

        if (_wrapPrice)
        {
            row = Label.DesiredSize.Height;
        }

        Label.Arrange(new Rect(0, 0, Label.DesiredSize.Width, row));
        double priceY = _wrapPrice ? row + LineGap : 0;
        double priceHeight = _wrapPrice ? Price.DesiredSize.Height : row;
        Price.Arrange(new Rect(Math.Max(0, final.Width - Price.DesiredSize.Width), priceY,
            Price.DesiredSize.Width, priceHeight));
        double left = _wrapSender || Label.DesiredSize.Width == 0 ? 0 : Label.DesiredSize.Width + Gap;
        double top = _wrapSender ? priceY + priceHeight + LineGap : 0;
        Sender.Arrange(new Rect(left, top, _wrapSender ? final.Width : Sender.DesiredSize.Width,
            _wrapSender ? Sender.DesiredSize.Height : row));
        return final;
    }
}
