using DanmakuLite.ViewModels.Diagnostics;

namespace DanmakuLite.Views.Diagnostics;

internal sealed class TrendPlot : FrameworkElement
{
    internal MetricTrend? Trend { get; set; }

    protected override void OnRender(DrawingContext context)
    {
        if (Trend is not { } trend)
        {
            return;
        }

        double height = Math.Max(0, ActualHeight - 6);
        double width = Math.Max(0, ActualWidth - 6);
        Pen line = new((Brush)FindResource("Line"), 1);
        for (int i = 0; i <= 3; i++)
        {
            double y = 3 + height * i / 3;
            context.DrawLine(line, new Point(0, y), new Point(ActualWidth, y));
        }

        Draw(trend.Primary, (Brush)FindResource("Mint"));
        Draw(trend.Secondary, (Brush)FindResource("Gold"), dashed: true);

        void Draw(double[] values, Brush brush, bool dashed = false)
        {
            // 接收与展示的速率经常相同，虚线让重叠时也能看到两条曲线。
            Pen pen = new(brush, 1.6) { DashStyle = dashed ? DashStyles.Dash : DashStyles.Solid };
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
