using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace RenderLab.WpfApp;

internal sealed class RowPainter : RowLayout<FormattedText>
{
    private static readonly FontFamily Family = new("Microsoft YaHei UI");
    private static readonly Dictionary<RowTone, Brush> Palette =
        Enum.GetValues<RowTone>().ToDictionary(color => color, MakeBrush);
    private static readonly Pen Outline = MakeOutline();

    internal double PixelsPerDip { get; set; } = 1;

    private static Brush MakeBrush(RowTone color)
    {
        uint value = (uint)color;
        SolidColorBrush brush = new(Color.FromArgb(
            (byte)(value >> 24), (byte)(value >> 16), (byte)(value >> 8), (byte)value));
        brush.Freeze();
        return brush;
    }

    private static Pen MakeOutline()
    {
        Pen pen = new(Palette[RowTone.GoldLine], 1);
        pen.Freeze();
        return pen;
    }

    protected override FormattedText Create(string text, RowTone color, int weight, double size)
    {
        Typeface face = new(Family, FontStyles.Normal, FontWeight.FromOpenTypeWeight(weight), FontStretches.Normal);
        return new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
            face, size, Palette[color], PixelsPerDip)
        { Trimming = TextTrimming.None };
    }

    protected override void SetSpan(FormattedText label, int start, int length, RowTone color, int weight, double size)
    {
        label.SetForegroundBrush(Palette[color], start, length);
        label.SetFontWeight(FontWeight.FromOpenTypeWeight(weight), start, length);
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
            context.DrawRoundedRectangle(Palette[box.Fill], outline, rect, box.Radius, box.Radius);
        }
        foreach (var label in Labels)
        {
            context.DrawText(label.Text, new Point(label.X, label.Y));
        }
    }
}
