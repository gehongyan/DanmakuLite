using System.Globalization;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;

namespace RenderLab.AvaloniaApp;

internal sealed class RowPainter : RowLayout<FormattedText>
{
    private static readonly FontFamily Family = new("Microsoft YaHei UI");
    private static readonly Dictionary<RowTone, ImmutableSolidColorBrush> Palette =
        Enum.GetValues<RowTone>().ToDictionary(color => color, color => new ImmutableSolidColorBrush((uint)color));
    private static readonly Pen Outline = new(Palette[RowTone.GoldLine], 1);

    protected override FormattedText Create(string text, RowTone color, int weight, double size)
    {
        Typeface face = new(Family, FontStyle.Normal, (FontWeight)weight);
        return new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
            face, size, Palette[color])
        { Trimming = TextTrimming.None };
    }

    protected override void SetSpan(FormattedText label, int start, int length, RowTone color, int weight, double size)
    {
        label.SetForegroundBrush(Palette[color], start, length);
        label.SetFontWeight((FontWeight)weight, start, length);
        label.SetFontSize(size, start, length);
    }

    protected override (double Width, double Height) Measure(FormattedText label, double maxWidth)
    {
        if (double.IsFinite(maxWidth))
        {
            label.MaxTextWidth = maxWidth;
        }
        return (label.Width, label.Height);
    }

    internal void Draw(DrawingContext context)
    {
        foreach (var box in Boxes)
        {
            Pen? outline = box.Fill == RowTone.GoldPanel ? Outline : null;
            double inset = outline == null ? 0 : .5;
            Rect rect = new(box.X + inset, box.Y + inset,
                Math.Max(0, box.Width - 2 * inset), Math.Max(0, box.Height - 2 * inset));
            context.DrawRectangle(Palette[box.Fill], outline, rect, box.Radius, box.Radius);
        }
        foreach (var label in Labels)
        {
            context.DrawText(label.Text, new Point(label.X, label.Y));
        }
    }
}
