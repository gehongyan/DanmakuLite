using DanmakuLite.Desktop.Controls.Images;
using DanmakuLite.Presentation;

namespace DanmakuLite.Desktop.Rendering;

// 每个可见容器拥有一份排版结果。悬停不改变排版宽度，读状态只影响左侧标记。
internal sealed class MessageDocument : IDisposable
{
    private const double Gap = 6;
    private readonly MessageParagraph _main;
    private readonly EmoteRun? _sticker;
    private Point _stickerPosition;
    private readonly WealthRun? _wealth;
    private readonly TitleRun? _title;
    private readonly BubbleDrawing? _bubble;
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
    internal void SetRepaint(Action? repaint)
    {
        _wealth?.SetRepaint(repaint);
        _title?.SetRepaint(repaint);
        _bubble?.SetRepaint(repaint);
    }

    internal EmoteRun? ImageAt(Point position) =>
        _sticker?.Bounds.Contains(position) == true ? _sticker : _main.ImageAt(position);

    internal MessageDocument(ChatLine line, FeedTypography font, ImageCache images, Action repaint,
        Control? owner = null)
    {
        Line = line;
        Reusable = line.Translation == null && line.Text.Length <= 512 && line.Nickname.Length <= 64
            && line.Medal?.GuardIcon == null && line.GiftIconUrl == null && line.Emoticons is not { Count: > 0 };
        _colors = font.Colors;
        ChatViewModel show = font.Display;
        if (show.ShowWealthLevel && line.WealthLevel > 0)
        {
            _wealth = new WealthRun(line.WealthLevel, font, images, repaint);
        }
        if (show.ShowUserTitle && line.Title is { } title)
        {
            _title = new TitleRun(title, font, images, repaint);
        }
        if (show.ShowChatBubble && line.Kind == MessageKind.Chat && BubbleStyle.Resolve(line.Decoration) is { } art)
        {
            _bubble = new BubbleDrawing(art, images, repaint);
        }
        if (line.StandaloneSticker(show) is { } sticker)
        {
            _sticker = new EmoteRun(images, sticker.Url, sticker.Label, font, MessageMetrics.StickerSide, repaint);
        }
        _main = MessageContent.Compose(line, font, images, repaint, _wealth, _title,
            senderOnly: _sticker != null, owner: owner);
        if (show.ShowTime)
        {
            _time = new MessageParagraph(font.Timestamp);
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

    // 先排时间和发送者，再将两者作为一个整体放进普通行、礼物或 SC 标题。
    private Size MeasureSender(double width)
    {
        _time?.Measure(width);
        double timeWidth = _time?.Width ?? 0;
        double timeHeight = _time?.Height ?? 0;
        double indent = _time == null || _main.Empty && _sticker == null ? 0 : timeWidth + MessageMetrics.TimeGap;
        bool stacked = indent > 0 && width - indent < MessageMetrics.MinimumBodyWidth;
        if (stacked)
        {
            indent = 0;
        }
        double gap = _main.Empty ? 0 : MessageMetrics.StickerGap;
        if (_sticker != null)
        {
            // 只缩窄左侧发送者的段落，图片独立占据右侧，换行不改变图片所在的列。
            _main.Measure(width - indent - gap - MessageMetrics.StickerSide);
            double rowHeight = Math.Max(_main.Height, MessageMetrics.StickerSide);
            double rowTop = stacked ? timeHeight + MessageMetrics.TimeLineGap : 0;
            _sender = new Point(indent, rowTop + (rowHeight - _main.Height) / 2);
            _stickerPosition = new Point(indent + _main.Width + gap,
                rowTop + (rowHeight - MessageMetrics.StickerSide) / 2);
            double center = _main.Empty ? rowHeight / 2 : _sender.Y + _main.FirstLineCenter;
            _timestamp = new Point(0, stacked || _time == null ? 0 : Math.Max(0, center - timeHeight / 2));
            return new Size(Math.Max(timeWidth, _stickerPosition.X + MessageMetrics.StickerSide), rowTop + rowHeight);
        }
        _main.Measure(width - indent);
        double height = stacked ? timeHeight + MessageMetrics.TimeLineGap + _main.Height
            : Math.Max(timeHeight, _main.Height);
        double top = stacked ? timeHeight + MessageMetrics.TimeLineGap : (height - _main.Height) / 2;
        _sender = new Point(indent, top);
        _timestamp = new Point(0, stacked || _time == null ? 0
            : Math.Max(0, top + _main.FirstLineCenter - timeHeight / 2));
        return new Size(Math.Max(timeWidth, indent + _main.Width), height);
    }

    private void PositionSender(double left, double top)
    {
        Vector offset = new(left, top);
        _sender += offset;
        _stickerPosition += offset;
        _timestamp += offset;
    }

    private double MeasurePlain()
    {
        Size sender = MeasureSender(Math.Max(1, _width - 7 - (_bubble?.CornerInset ?? 0)));
        PositionSender(2, 3);
        return 6 + sender.Height;
    }

    private double MeasureSuperChat()
    {
        const double left = 11;
        const double top = 11;
        double inner = Math.Max(1, _width - 3 - 2 * left);
        _tag?.Measure(inner);
        _price?.Measure(inner);
        Size sender = MeasureSender(inner);
        _body?.Measure(inner);
        double tag = _tag?.Width ?? 0;
        double amount = _price?.Width ?? 0;
        double first = tag + amount + (tag > 0 && amount > 0 ? Gap : 0);
        bool wrapPrice = first > inner;
        bool wrapSender = sender.Width > 0 && first > 0
            && (first + Gap + sender.Width > inner || _main.Multiline || _sender.Y > 0);
        double row = wrapPrice ? _tag?.Height ?? 0 : Math.Max(_price?.Height ?? 0, _tag?.Height ?? 0);
        if (!wrapSender)
        {
            row = Math.Max(row, sender.Height);
        }

        _label = new Point(left, top + (row - (_tag?.Height ?? 0)) / 2);
        _amount = new Point(left + inner - amount, top + (wrapPrice ? row + 3 : (row - (_price?.Height ?? 0)) / 2));
        if (wrapPrice)
        {
            row += 3 + (_price?.Height ?? 0);
        }
        if (wrapSender)
        {
            PositionSender(left, top + row + 3);
            row += 3 + sender.Height;
        }
        else
        {
            PositionSender(left + (tag == 0 ? 0 : tag + Gap), top + (row - sender.Height) / 2);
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
        _price?.Measure(Math.Min(narrow ? 222 : 112, inner));
        double priceWidth = _price == null ? 0 : _price.Width + Gap;
        Size sender = MeasureSender(narrow ? inner : Math.Max(1, inner - priceWidth));
        double priceHeight = _price?.Height ?? 0;
        double row = narrow ? sender.Height + priceHeight : Math.Max(sender.Height, priceHeight);
        PositionSender(left, narrow ? top : top + (row - sender.Height) / 2);
        _amount = new Point(left + inner - (_price?.Width ?? 0),
            narrow ? top + sender.Height : top + (row - priceHeight) / 2);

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
        else if (_bubble != null)
        {
            Rect background = new(0, 1, Math.Max(0, _width - 3), _height - 2);
            _bubble.Draw(context, background, Line.CanMarkRead && !Line.IsMarkedRead);
        }
        _time?.Draw(context, _timestamp, outline);
        _tag?.Draw(context, _label, outline);
        _main.Draw(context, _sender, outline);
        if (_sticker != null)
        {
            if (outline != null)
            {
                _sticker.DrawOutline(outline, context, _stickerPosition);
            }
            _sticker.Draw(context, _stickerPosition);
        }
        _body?.Draw(context, _detail, outline);
        _price?.Draw(context, _amount, outline);
        _unitPrice?.Draw(context, _unit, outline);
    }

    public void Dispose()
    {
        _bubble?.Dispose();
        _main.Dispose();
        _sticker?.Dispose();
        _tag?.Dispose();
        _body?.Dispose();
        _time?.Dispose();
        _price?.Dispose();
        _unitPrice?.Dispose();
    }
}
