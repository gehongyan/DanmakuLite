using Avalonia.Media.Immutable;
using Avalonia.Media.TextFormatting;

namespace DanmakuLite.Desktop.Themes;

// 只复用已经成形的字形。底色和图片保持原样，主文字仍由 Avalonia 按原始位置绘制。
internal sealed class TextOutline(bool light, double scale)
{
    private readonly ImmutableSolidColorBrush _edge = new(light ? Colors.White : Colors.Black, .86);
    private readonly double _step = 1 / scale;

    internal bool Light { get; } = light;
    internal double Scale { get; } = scale;

    internal void Draw(DrawingContext context, TextLayout layout, Point origin)
    {
        double y = origin.Y;
        foreach (TextLine line in layout.TextLines)
        {
            double x = origin.X + line.Start;
            foreach (TextRun run in line.TextRuns)
            {
                if (run is not DrawableTextRun part)
                {
                    continue;
                }
                if (part is ShapedTextRun text && NeedsOutline(text))
                {
                    double top = y + line.Baseline - text.Baseline;
                    DrawAt(context, text.GlyphRun, x - _step, top);
                    DrawAt(context, text.GlyphRun, x + _step, top);
                    DrawAt(context, text.GlyphRun, x, top - _step);
                    DrawAt(context, text.GlyphRun, x, top + _step);
                }
                else if (part is IOutlinedRun inline)
                {
                    inline.DrawOutline(this, context, new Point(x, y + line.Baseline - part.Baseline));
                }
                x += part.Size.Width;
            }
            y += line.Height;
        }
    }

    private bool NeedsOutline(ShapedTextRun text)
    {
        if (text.Properties.ForegroundBrush is not ISolidColorBrush brush || text.GlyphRun.GlyphInfos.Count == 0
            || text.GlyphRun.GlyphTypeface.FamilyName.Contains("Emoji", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        // 跳过反色按钮上的深色字或浅色字，避免加边后文字变粗。
        Color color = brush.Color;
        double luma = .299 * color.R + .587 * color.G + .114 * color.B;
        return (Light ? 255 - luma : luma) * brush.Opacity * color.A / 255 > 51;
    }

    private void DrawAt(DrawingContext context, GlyphRun run, double x, double y)
    {
        using var offset = context.PushTransform(Matrix.CreateTranslation(x, y));
        context.DrawGlyphRun(_edge, run);
    }
}
