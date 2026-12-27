using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using DanmakuLite.Bilibili.Messages;

namespace RenderLab.AvaloniaApp;

internal sealed class DrawnRow : Control
{
    private readonly RowPainter _painter = new();
    internal static int Paints { get; private set; }

    public DrawnRow()
    {
        DataContextChanged += (_, _) =>
        {
            _painter.Clear();
            InvalidateMeasure();
            InvalidateVisual();
        };
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        double width = double.IsFinite(availableSize.Width) ? availableSize.Width : 400;
        double height = _painter.Arrange((DataContext as TimelineEntry)?.Message, width);
        return new Size(width, height);
    }

    public override void Render(DrawingContext context)
    {
        Paints++;
        _painter.Draw(context);
    }
}
