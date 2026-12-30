using Avalonia.Media.TextFormatting;
using DanmakuLite.Presentation;

namespace DanmakuLite.Desktop.Rendering;

internal sealed class FeedTypography(ChatViewModel display, Palette palette)
{
    private static readonly FontFamily Family = new("Microsoft YaHei UI, Microsoft YaHei, Segoe UI");
    internal static readonly Typeface Regular = new(Family);
    internal static readonly Typeface Strong = new(Family, FontStyle.Normal, FontWeight.SemiBold);
    private static readonly Typeface Numeric = new("Segoe UI", FontStyle.Normal, FontWeight.SemiBold);
    private static readonly Typeface Bold = new(Family, FontStyle.Normal, FontWeight.Bold);

    private readonly Dictionary<(string Text, double Size, Color Color, double Limit), BadgeLabel> _labels = [];

    internal ChatViewModel Display { get; } = display;
    internal Palette Colors { get; } = palette;
    internal double Size { get; } = display.TextSize;
    internal TextRunProperties Body { get; } = Style(Regular, display.TextSize, palette.Ink);
    internal TextRunProperties Nick { get; } = Style(Strong, display.TextSize, palette.Muted);
    internal TextRunProperties Gift { get; } = Style(Strong, display.TextSize, palette.Mint);
    internal TextRunProperties GiftCount { get; } = Style(Numeric, display.TextSize, palette.Mint);
    internal TextRunProperties GiftPrice { get; } = Style(Numeric, display.TextSize, palette.Ink);
    internal TextRunProperties SuperChatPrice { get; } = Style(Numeric, display.TextSize, palette.Gold);
    internal TextRunProperties Sender { get; } = Style(Strong, display.TextSize, palette.Ink);
    internal TextRunProperties Timestamp { get; } =
        Style(new Typeface(new FontFamily(MessageMetrics.NumericFont)), 11, palette.Muted);
    internal TextRunProperties Meta { get; } = Style(Regular, 11, palette.Muted);
    internal TextRunProperties Note { get; } = Style(Regular, 12, palette.Muted);
    internal TextRunProperties Value { get; } = Style(Strong, display.TextSize, palette.Gold);

    internal int LabelCount => _labels.Count;

    internal BadgeLabel Label(string text, double size, ISolidColorBrush brush, double limit = 110)
    {
        var key = (text, size, brush.Color, limit);
        if (_labels.TryGetValue(key, out BadgeLabel? label))
        {
            return label.Retain();
        }

        TextLayout layout = new(text, Bold, size, brush, maxLines: 1, maxWidth: limit,
            textTrimming: TextTrimming.CharacterEllipsis);
        label = new BadgeLabel(layout, () => _labels.Remove(key));
        _labels.Add(key, label);
        return label;
    }

    internal static TextRunProperties Style(Typeface face, double size, IBrush color) =>
        new GenericTextRunProperties(face, size, foregroundBrush: color);
}
