using Avalonia.Media.TextFormatting;

namespace DanmakuLite.Desktop.Rendering;

internal sealed class FeedTypography(ChatViewModel display, Palette palette)
{
    private static readonly FontFamily Family = new("Microsoft YaHei UI, Microsoft YaHei, Segoe UI");
    internal static readonly Typeface Regular = new(Family);
    internal static readonly Typeface Strong = new(Family, FontStyle.Normal, FontWeight.SemiBold);

    private readonly Dictionary<(string Text, double Size, Color Color, double Limit), BadgeLabel> _labels = [];

    internal ChatViewModel Display { get; } = display;
    internal Palette Colors { get; } = palette;
    internal double Size { get; } = display.TextSize;
    internal TextRunProperties Body { get; } = Style(Regular, display.TextSize, palette.Ink);
    internal TextRunProperties Nick { get; } = Style(Strong, display.TextSize, palette.Mint);
    internal TextRunProperties Sender { get; } = Style(Strong, display.TextSize, palette.Ink);
    internal TextRunProperties Meta { get; } = Style(Regular, display.TextSize - 2, palette.Muted);
    internal TextRunProperties Value { get; } = Style(Strong, display.TextSize, palette.Gold);
    internal TextRunProperties Translation { get; } = Style(Regular, display.TextSize, palette.Mint);
    internal TextRunProperties Subdued { get; } = Style(Regular, display.TextSize, palette.Muted);

    internal int LabelCount => _labels.Count;

    internal BadgeLabel Label(string text, double size, ISolidColorBrush brush, double limit = 110)
    {
        var key = (text, size, brush.Color, limit);
        if (_labels.TryGetValue(key, out BadgeLabel? label))
        {
            return label.Retain();
        }

        TextLayout layout = new(text, Strong, size, brush, maxLines: 1, maxWidth: limit,
            textTrimming: TextTrimming.CharacterEllipsis);
        label = new BadgeLabel(layout, () => _labels.Remove(key));
        _labels.Add(key, label);
        return label;
    }

    internal static TextRunProperties Style(Typeface face, double size, IBrush color) =>
        new GenericTextRunProperties(face, size, foregroundBrush: color);
}
