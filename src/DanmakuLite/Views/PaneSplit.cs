using DanmakuLite.Models;

namespace DanmakuLite.Views;

internal sealed class PaneSplit : Grid
{
    private const double Divider = 6;

    internal static Size Minimum(PaneNode node)
    {
        if (node.First == null || node.Second == null) return new Size(244, 100);
        var first = Minimum(node.First);
        var second = Minimum(node.Second);
        return node.Vertical
            ? new Size(Math.Max(first.Width, second.Width), first.Height + Divider + second.Height)
            : new Size(first.Width + Divider + second.Width, Math.Max(first.Height, second.Height));
    }

    internal PaneSplit(PaneNode node, FrameworkElement first, FrameworkElement second, Action<double> resized)
    {
        var a = Minimum(node.First!);
        var b = Minimum(node.Second!);
        var ratio = new GridLength(node.Ratio, GridUnitType.Star);
        var rest = new GridLength(1 - node.Ratio, GridUnitType.Star);
        var handle = new GridSplitter
        {
            ResizeBehavior = GridResizeBehavior.PreviousAndNext,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch,
            ResizeDirection = node.Vertical ? GridResizeDirection.Rows : GridResizeDirection.Columns,
            ToolTip = "拖动调整面板大小", ShowsPreview = false, Focusable = false
        };
        handle.SetResourceReference(BackgroundProperty, "Line");
        handle.MouseEnter += (_, _) => handle.SetResourceReference(BackgroundProperty, "AccentLine");
        handle.MouseLeave += (_, _) => handle.SetResourceReference(BackgroundProperty, "Line");
        handle.DragCompleted += (_, e) =>
        {
            double total = (node.Vertical ? ActualHeight : ActualWidth) - Divider;
            if (e.Canceled || total <= 0) return;
            double length = node.Vertical ? RowDefinitions[0].ActualHeight : ColumnDefinitions[0].ActualWidth;
            resized(length / total);
        };
        if (node.Vertical)
        {
            RowDefinitions.Add(new RowDefinition { Height = ratio, MinHeight = a.Height });
            RowDefinitions.Add(new RowDefinition { Height = new GridLength(Divider) });
            RowDefinitions.Add(new RowDefinition { Height = rest, MinHeight = b.Height });
            SetRow(handle, 1);
            SetRow(second, 2);
        }
        else
        {
            ColumnDefinitions.Add(new ColumnDefinition { Width = ratio, MinWidth = a.Width });
            ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Divider) });
            ColumnDefinitions.Add(new ColumnDefinition { Width = rest, MinWidth = b.Width });
            SetColumn(handle, 1);
            SetColumn(second, 2);
        }
        Children.Add(first);
        Children.Add(second);
        Children.Add(handle);
    }
}
