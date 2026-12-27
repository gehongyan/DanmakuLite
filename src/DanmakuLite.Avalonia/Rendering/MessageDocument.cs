using Avalonia.Media.TextFormatting;
using DanmakuLite.Desktop.Controls.Images;

namespace DanmakuLite.Desktop.Rendering;

// 每个可见容器拥有一份排版结果。读状态和鼠标悬停只重画底色与按钮。
internal sealed class MessageDocument : IDisposable
{
    private readonly MessageParagraph _main;
    private readonly MessageParagraph? _body;
    private readonly MessageParagraph? _tag;
    private readonly MessageParagraph? _price;
    private readonly MessageKind _kind;
    private readonly Palette _colors;
    private readonly double _fontSize;
    private readonly Pen? _outline;
    private double _width;
    private double _height;
    private double _inset;
    private double _mainLeft;
    private double _mainTop;
    private double _bodyTop;
    private double _priceTop;
    private double _tagTop;
    private double _right;

    internal ChatLine Line { get; }
    internal bool Reusable { get; }

    internal MessageDocument(ChatLine line, FeedTypography font, ImageCache images, Action repaint)
    {
        Line = line;
        Reusable = line.Translation == null && line.Text.Length <= 512 && line.Nickname.Length <= 64
            && line.Medal?.GuardIcon == null && line.GiftIconUrl == null && line.Emoticons is not { Count: > 0 };
        _kind = line.Kind;
        _colors = font.Colors;
        _fontSize = font.Size;
        _main = new MessageParagraph(font.Body);
        ChatViewModel show = font.Display;
        if (_kind == MessageKind.SuperChat)
        {
            _outline = new Pen(_colors.GoldLine, 1);
            if (show.ShowSuperChatLabel)
            {
                _tag = new MessageParagraph(font.Body);
                _tag.Add(new BadgeRun(font, "SC", font.Size - 2, _colors.OnGold, _colors.Gold));
            }
            if (show.ShowSuperChatPrice)
            {
                _price = new MessageParagraph(font.Value);
                _price.Add(line.Price);
            }
        }

        if (show.ShowTime)
        {
            _main.Add(line.Time, font.Meta);
        }
        if (line.IsAnchor)
        {
            _main.Add(new BadgeRun(font, "主播", font.Size - 2, _colors.OnMint, _colors.Mint));
        }
        if (_kind is not (MessageKind.Chat or MessageKind.Gift or MessageKind.SuperChat)
            || line.Event == LiveEventKind.Mirror)
        {
            _main.Add(new BadgeRun(font, line.EventLabel, font.Size - 2, _colors.Mint, _colors.AccentPanel));
        }
        if (show.ShowWealthLevel && line.WealthLevel > 0)
        {
            _main.Add(new BadgeRun(font, $"Lv.{line.WealthLevel}", font.Size - 3,
                _colors.Gold, _colors.GoldPanel, _colors.GoldLine));
        }
        if (show.ShowMedals && line.Medal != null)
        {
            _main.Add(new BadgeRun(line.Medal, font, images, repaint));
        }

        bool sc = _kind == MessageKind.SuperChat;
        if (show.ShowNickname && !string.IsNullOrWhiteSpace(line.Nickname))
        {
            TextRunProperties nameStyle = sc ? font.Value :
                _kind == MessageKind.Chat ? font.Nick : font.Sender;
            if (!_main.Empty && line.Nickname.Length <= 5 && !line.Nickname.Any(char.IsControl))
            {
                _main.Add(new NameRun(line.Nickname, nameStyle, sc ? 0 : 7));
            }
            else
            {
                _main.Add(sc ? line.Nickname : line.Nickname + "  ", nameStyle);
            }
        }

        string text = show.ShowNickname ? line.Text : line.TextWithoutNames;
        if (sc)
        {
            _body = new MessageParagraph(font.Body);
            _body.Add(text);
        }
        else if (_kind == MessageKind.Gift)
        {
            if (show.ShowGiftIcon)
            {
                if (line.GiftIconUrl is { } url)
                {
                    _main.Add(new EmoteRun(images, url, "礼", font, font.Size * 1.65, repaint));
                }
                else
                {
                    _main.Add(new BadgeRun(font, "礼", font.Size - 2, _colors.OnMint, _colors.Mint));
                }
            }
            _main.Add(text, font.Nick);
            if (show.ShowGiftCount)
            {
                _main.Add(" " + line.Count.Replace(' ', '\u00a0'), font.Sender);
            }
            if (show.ShowGiftPrice && line.GiftPrice is { } price)
            {
                _price = new MessageParagraph(font.Value);
                _price.Add(price);
            }
            if (show.ShowBlindBox && line.BoxSource != null)
            {
                _body = new MessageParagraph(font.Meta);
                _body.Add(line.BoxSource);
                if (show.ShowGiftPrice && line.BoxPrice != null)
                {
                    _body.Add("  " + line.BoxPrice);
                }
            }
        }
        else
        {
            if (line.Translation == null || line.ShowOriginal)
            {
                AddText(text, line.Emoticons, font, images, repaint);
            }
            if (line.Translation != null)
            {
                _main.Add((line.ShowOriginal ? "\n" : "") + line.Translation, font.Translation);
            }
        }
    }

    private void AddText(string text, IReadOnlyList<ChatEmoticon>? icons, FeedTypography font,
        ImageCache images, Action repaint)
    {
        if (!font.Display.ShowEmoticons || icons is not { Count: > 0 })
        {
            _main.Add(text);
            return;
        }

        int offset = 0;
        // 独立大表情和文字内嵌表情共用替代文字。限制一行的图片请求数。
        for (int i = 0; i < 24 && offset < text.Length; i++)
        {
            ChatEmoticon? next = null;
            int first = text.Length;
            foreach (ChatEmoticon icon in icons)
            {
                if (icon.Label.Length == 0)
                {
                    continue;
                }
                int index = text.IndexOf(icon.Label, offset, StringComparison.Ordinal);
                if (index >= 0 && index < first)
                {
                    first = index;
                    next = icon;
                }
            }
            if (next == null)
            {
                break;
            }
            if (first != offset)
            {
                _main.Add(text[offset..first]);
            }
            double side = text.Length == next.Label.Length ? font.Size * 2.6 : font.Size * 1.5;
            _main.Add(new EmoteRun(images, next.Url, next.Label, font, side, repaint));
            offset = first + next.Label.Length;
        }
        if (offset < text.Length)
        {
            _main.Add(text[offset..]);
        }
    }

    internal double Measure(double width)
    {
        if (_width == width && _height > 0)
        {
            return _height;
        }

        _width = width;
        bool card = _kind is MessageKind.SuperChat or MessageKind.Gift;
        _inset = card ? 9 : 4;
        double inner = Math.Max(1, width - _inset * 2);
        _right = _inset + inner;
        _price?.Measure(inner);
        _tag?.Measure(inner);
        double first = _tag == null ? 0 : _tag.Width + 5;
        double last = _price == null ? 0 : _price.Width + 8;
        double remaining = inner - first - last;
        bool stacked = remaining < _fontSize * 7;
        if (_kind == MessageKind.SuperChat && !_main.Empty)
        {
            _main.Measure(inner);
            stacked = _main.Width > remaining || _main.Height > _fontSize * 2;
        }

        double top = card ? 8 : 3;
        double header = Math.Max(_price?.Height ?? 0, _tag?.Height ?? 0);
        double rows;
        if (stacked && header > 0)
        {
            _main.Measure(inner);
            _mainLeft = _inset;
            _tagTop = top + (header - (_tag?.Height ?? 0)) / 2;
            _priceTop = top + (header - (_price?.Height ?? 0)) / 2;
            _mainTop = top + header + (_main.Empty ? 0 : 3);
            rows = _mainTop + _main.Height;
        }
        else
        {
            _main.Measure(remaining);
            _mainLeft = _inset + first;
            double height = Math.Max(header, _main.Height);
            _tagTop = top + (height - (_tag?.Height ?? 0)) / 2;
            _priceTop = top + (height - (_price?.Height ?? 0)) / 2;
            _mainTop = top + (height - _main.Height) / 2;
            rows = top + height;
        }
        _body?.Measure(inner);
        _bodyTop = rows + (rows > top ? 3 : 0);
        double end = _body == null ? rows : _bodyTop + _body.Height;
        _height = Math.Ceiling(Math.Max(_fontSize + 8, end + top));
        return _height;
    }

    internal void Draw(DrawingContext context, Point origin)
    {
        using var offset = context.PushTransform(Matrix.CreateTranslation(origin.X, origin.Y));
        if (_kind is MessageKind.Gift or MessageKind.SuperChat)
        {
            Rect card = new(.5, 2.5, Math.Max(0, _width - 1), Math.Max(0, _height - 5));
            context.DrawRectangle(_kind == MessageKind.Gift ? _colors.AccentPanel : _colors.GoldPanel,
                _outline, card, 8, 8);
        }
        _tag?.Draw(context, _inset, _tagTop);
        _main.Draw(context, _mainLeft, _mainTop);
        _body?.Draw(context, _inset, _bodyTop);
        if (_price != null)
        {
            _price.Draw(context, _right - _price.Width, _priceTop);
        }
    }

    public void Dispose()
    {
        _main.Dispose();
        _tag?.Dispose();
        _body?.Dispose();
        _price?.Dispose();
    }
}
