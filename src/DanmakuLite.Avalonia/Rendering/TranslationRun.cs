using Avalonia.Media.TextFormatting;

namespace DanmakuLite.Desktop.Rendering;

internal sealed class TranslationRun(FeedTypography font) : DrawableTextRun, IDisposable
{
    private readonly BadgeLabel _left = font.Label("文", 10, font.Colors.Mint);
    private readonly BadgeLabel _right = font.Label("A", 10, font.Colors.Mint);

    public override TextRunProperties Properties => font.Body;
    public override int Length => 1;
    public override Size Size => new(22, 16);
    public override double Baseline => 12;

    public override void Draw(DrawingContext context, Point origin)
    {
        _left.Draw(context, origin);
        _right.Draw(context, new Point(origin.X + 18 - _right.Width, origin.Y + 16 - _right.Height));
    }

    public void Dispose()
    {
        _left.Release();
        _right.Release();
    }
}
