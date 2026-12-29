using Avalonia.Media.TextFormatting;

namespace DanmakuLite.Desktop.Rendering;

/// <summary>无图片的礼物使用主题色符号。独立度量图标，避免符号字体的行距撑高整个段落。</summary>
internal sealed class GiftRun(FeedTypography font) : DrawableTextRun, IOutlinedRun, IDisposable
{
    private static readonly Typeface Symbols = new("Segoe UI Symbol");
    private readonly TextLayout _glyph = new("🎁", Symbols, font.Size * 1.1, font.Colors.Mint);

    public override TextRunProperties Properties => font.Gift;
    public override int Length => 1;
    public override Size Size => new(font.Size * 1.6, font.Size * 1.2);
    public override double Baseline => font.Size * .95;

    private Point Centered(Point origin) => new(origin.X, origin.Y + (Size.Height - _glyph.Height) / 2);

    public void DrawOutline(TextOutline outline, DrawingContext context, Point origin) =>
        outline.Draw(context, _glyph, Centered(origin));

    public override void Draw(DrawingContext context, Point origin) => _glyph.Draw(context, Centered(origin));

    public void Dispose() => _glyph.Dispose();
}
