using DanmakuLite.ViewModels.Diagnostics;

namespace DanmakuLite.Desktop.Views.Diagnostics;

internal sealed class TrendPlot(MetricTrend trend) : Control
{
    public override void Render(DrawingContext context)
    {
        Palette colors = Palette.Current;
        double height = Math.Max(0, Bounds.Height - 6);
        double width = Math.Max(0, Bounds.Width - 6);
        Pen line = new(colors.Line, 1);
        for (int i = 0; i <= 3; i++)
        {
            double y = 3 + height * i / 3;
            context.DrawLine(line, new Point(0, y), new Point(Bounds.Width, y));
        }

        Draw(trend.Primary, colors.Mint);
        Draw(trend.Secondary, colors.Gold, dashed: true);

        void Draw(double[] values, IBrush brush, bool dashed = false)
        {
            Pen pen = new(brush, 1.6, dashed ? DashStyle.Dash : null);
            Point? previous = null;
            for (int i = 0; i < trend.Count; i++)
            {
                if (!double.IsFinite(values[i]))
                {
                    previous = null;
                    continue;
                }
                double x = 3 + width * (MetricTrend.Capacity - trend.Count + i) / (MetricTrend.Capacity - 1);
                Point point = new(x, 3 + height * (1 - values[i]));
                if (previous is { } start)
                {
                    context.DrawLine(pen, start, point);
                }
                if (i == trend.Count - 1 || !double.IsFinite(values[i + 1]))
                {
                    context.DrawEllipse(brush, null, point, 2.4, 2.4);
                }
                previous = point;
            }
        }
    }
}
