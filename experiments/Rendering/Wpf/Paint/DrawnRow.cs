using System.Windows;
using System.Windows.Media;
using DanmakuLite.ViewModels;

namespace RenderLab.WpfApp;

internal sealed class DrawnRow : FrameworkElement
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
        _painter.PixelsPerDip = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        double height = _painter.Arrange((DataContext as ChatLine)?.Entry.Message, width);
        return new Size(width, height);
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        _painter.Clear();
        InvalidateMeasure();
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        Paints++;
        _painter.Draw(drawingContext);
    }
}
