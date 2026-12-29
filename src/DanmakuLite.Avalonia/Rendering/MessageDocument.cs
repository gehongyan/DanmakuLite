using DanmakuLite.Desktop.Controls.Images;

namespace DanmakuLite.Desktop.Rendering;

// 每个可见容器拥有一份排版结果。读状态和鼠标悬停只重画底色与按钮。
internal sealed class MessageDocument : IDisposable
{
    private const double Gap = 6;
    private readonly MessageParagraph _main;
    private readonly MessageParagraph? _time;
    private readonly MessageParagraph? _body;
    private readonly MessageParagraph? _tag;
    private readonly MessageParagraph? _price;
    private readonly MessageParagraph? _unitPrice;
    private readonly Palette _colors;
    private readonly Pen? _outline;
    private double _width;
    private double _height;
    private Point _sender;
    private Point _amount;
    private Point _timestamp;
    private Point _label;
    private Point _detail;
    private Point _unit;

    internal ChatLine Line { get; }
    internal bool Reusable { get; }
    internal EmoteRun? ImageAt(Point position) => _main.ImageAt(position);

    internal MessageDocument(ChatLine line, FeedTypography font, ImageCache images, Action repaint)
    {
        Line = line;
        Reusable = line.Translation == null && line.Text.Length <= 512 && line.Nickname.Length <= 64
            && line.Medal?.GuardIcon == null && line.GiftIconUrl == null && line.Emoticons is not { Count: > 0 };
        _colors = font.Colors;
        _main = MessageContent.Compose(line, font, images, repaint);
        ChatViewModel show = font.Display;
        if (show.ShowTime && line.Kind != MessageKind.SuperChat)
        {
            _time = new MessageParagraph(font.Meta);
            _time.Add(line.Time);
        }
        if (line.Kind == MessageKind.SuperChat)
        {
            _outline = new Pen(_colors.GoldLine, 1);
            if (show.ShowSuperChatLabel)
            {
                _tag = new MessageParagraph(font.Meta);
                _tag.Add(new BadgeRun(font, "SC", 11, _colors.OnGold, _colors.Gold, trailing: 0));
            }
            if (show.ShowSuperChatPrice)
            {
                _price = new MessageParagraph(font.SuperChatPrice);
                _price.Add(line.Price);
            }
            _body = new MessageParagraph(font.Body);
            _body.Add(line.Text);
        }
        else if (line.Kind == MessageKind.Gift)
        {
            if (show.ShowGiftCount || show.ShowGiftPrice && line.GiftPrice != null)
            {
                _price = new MessageParagraph(font.GiftCount);
                if (show.ShowGiftCount)
                {
                    _price.Add(line.Count.Replace(' ', '\u00A0'));
                }
                if (show.ShowGiftPrice && line.GiftPrice is { } price)
                {
                    _price.Add((show.ShowGiftCount ? "  " : "") + price.Replace(' ', '\u00A0'), font.GiftPrice);
                }
            }
            if (show.ShowBlindBox && line.BoxSource != null)
            {
                _body = new MessageParagraph(font.Note);
                _body.Add(line.BoxSource);
                if (show.ShowGiftPrice && line.BoxPrice != null)
                {
                    _unitPrice = new MessageParagraph(font.Note);
                    _unitPrice.Add(line.BoxPrice);
                }
            }
        }
    }

    internal double Measure(double width)
    {
        if (_width == width && _height > 0)
        {
            return _height;
        }

        _width = width;
        _height = Math.Ceiling(Line.Kind switch
        {
            MessageKind.SuperChat => MeasureSuperChat(),
            MessageKind.Gift => MeasureGift(),
            _ => MeasurePlain()
        });
        return _height;
    }

    private double MeasurePlain()
    {
        double inner = Math.Max(1, _width - 7);
        _time?.Measure(inner);
        _timestamp = new Point(2, 6);
        double indent = _time == null ? 0 : _time.Width + 3;
        _main.Measure(inner - indent);
        _sender = new Point(2 + indent, 3);
        return 6 + Math.Max(_main.Height, _time == null ? 0 : _time.Height + 3);
    }

    private double MeasureSuperChat()
    {
        const double left = 11;
        const double top = 11;
        double inner = Math.Max(1, _width - 3 - 2 * left);
        _tag?.Measure(inner);
        _price?.Measure(inner);
        _main.Measure(inner);
        _body?.Measure(inner);
        double tag = _tag?.Width ?? 0;
        double amount = _price?.Width ?? 0;
        double first = tag + amount + (tag > 0 && amount > 0 ? Gap : 0);
        bool wrapPrice = first > inner;
        bool wrapSender = !_main.Empty && first > 0 && (first + Gap + _main.Width > inner || _main.Multiline);
        double row = wrapPrice ? _tag?.Height ?? 0 : Math.Max(_price?.Height ?? 0, _tag?.Height ?? 0);
        if (!wrapSender)
        {
            row = Math.Max(row, _main.Height);
        }

        _label = new Point(left, top + (row - (_tag?.Height ?? 0)) / 2);
        _amount = new Point(left + inner - amount, top + (wrapPrice ? row + 3 : (row - (_price?.Height ?? 0)) / 2));
        if (wrapPrice)
        {
            row += 3 + (_price?.Height ?? 0);
        }
        if (wrapSender)
        {
            _sender = new Point(left, top + row + 3);
            row += 3 + _main.Height;
        }
        else
        {
            _sender = new Point(left + (tag == 0 ? 0 : tag + Gap), top + (row - _main.Height) / 2);
        }

        _detail = new Point(left, top + row + (row > 0 ? 4 : 0));
        return _detail.Y + (_body?.Height ?? 0) + top;
    }

    private double MeasureGift()
    {
        const double left = 8;
        const double top = 9;
        double inner = Math.Max(1, _width - 3 - 2 * left);
        bool narrow = inner < 200;
        _time?.Measure(inner);
        _price?.Measure(Math.Min(narrow ? 222 : 112, inner));
        double timeWidth = _time == null ? 0 : _time.Width + 3;
        double priceWidth = _price == null ? 0 : _price.Width + Gap;
        double timeHeight = _time == null ? 0 : _time.Height + 3;
        _main.Measure(narrow ? inner : inner - timeWidth - priceWidth);
        double priceHeight = _price?.Height ?? 0;
        double row = narrow ? timeHeight + _main.Height + priceHeight
            : Math.Max(timeHeight, Math.Max(_main.Height, priceHeight));
        _timestamp = new Point(left, top + 3);
        _sender = narrow ? new Point(left, top + timeHeight)
            : new Point(left + timeWidth, top + (row - _main.Height) / 2);
        _amount = new Point(left + inner - (_price?.Width ?? 0),
            narrow ? _sender.Y + _main.Height : top + (row - priceHeight) / 2);

        if (_body != null)
        {
            _unitPrice?.Measure(Math.Min(106, inner));
            double unitWidth = _unitPrice == null ? 0 : _unitPrice.Width + 7;
            _body.Measure(narrow ? inner : inner - unitWidth);
            double unitHeight = _unitPrice?.Height ?? 0;
            double detailHeight = narrow ? _body.Height + unitHeight : Math.Max(_body.Height, unitHeight);
            double detailTop = top + row + 3;
            _detail = new Point(left, narrow ? detailTop : detailTop + (detailHeight - _body.Height) / 2);
            _unit = new Point(left + inner - (_unitPrice?.Width ?? 0),
                detailTop + (narrow ? _body.Height : (detailHeight - unitHeight) / 2));
            row += 3 + detailHeight;
        }
        return row + 2 * top;
    }

    internal void Draw(DrawingContext context, Point origin, TextOutline? outline)
    {
        using var offset = context.PushTransform(Matrix.CreateTranslation(origin.X, origin.Y));
        if (Line.Kind == MessageKind.Gift)
        {
            Rect card = new(0, 3, Math.Max(0, _width - 3), _height - 6);
            context.DrawRectangle(_colors.AccentPanel, null, card, 8, 8);
        }
        else if (Line.Kind == MessageKind.SuperChat)
        {
            Rect card = new(.5, 3.5, Math.Max(0, _width - 4), _height - 7);
            context.DrawRectangle(_colors.GoldPanel, _outline, card, 9, 9);
        }
        _time?.Draw(context, _timestamp, outline);
        _tag?.Draw(context, _label, outline);
        _main.Draw(context, _sender, outline);
        _body?.Draw(context, _detail, outline);
        _price?.Draw(context, _amount, outline);
        _unitPrice?.Draw(context, _unit, outline);
    }

    public void Dispose()
    {
        _main.Dispose();
        _tag?.Dispose();
        _body?.Dispose();
        _time?.Dispose();
        _price?.Dispose();
        _unitPrice?.Dispose();
    }
}
