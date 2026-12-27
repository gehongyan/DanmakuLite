using Avalonia.Media.TextFormatting;

namespace DanmakuLite.Desktop.Rendering;

internal sealed class FeedTypography(ChatViewModel display, Palette palette)
{
    private static readonly FontFamily Family = new("Microsoft YaHei UI, Microsoft YaHei, Segoe UI");
    internal static readonly Typeface Regular = new(Family);
    internal static readonly Typeface Strong = new(Family, FontStyle.Normal, FontWeight.SemiBold);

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

    internal static TextRunProperties Style(Typeface face, double size, IBrush color) =>
        new GenericTextRunProperties(face, size, foregroundBrush: color);
}
