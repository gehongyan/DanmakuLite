using DanmakuLite.Models.Layout;

namespace DanmakuLite.Views.Workspace;

internal sealed class PaneSplit : Grid
{
    internal PaneSplit(
        PaneNode node,
        FeedGroup available,
        FrameworkElement first,
        FrameworkElement second,
        Action<double> resized)
    {
        const double divider = WorkspaceViewport.Divider;
        (PaneNode? firstNode, PaneNode? secondNode) = node.Branches();
        PaneSize a = WorkspaceViewport.Minimum(firstNode, available);
        PaneSize b = WorkspaceViewport.Minimum(secondNode, available);
        GridLength ratio = new(node.Ratio, GridUnitType.Star);
        GridLength rest = new(1 - node.Ratio, GridUnitType.Star);
        GridSplitter handle = new()
        {
            ResizeBehavior = GridResizeBehavior.PreviousAndNext,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch,
            ResizeDirection = node.Vertical ? GridResizeDirection.Rows : GridResizeDirection.Columns,
            ToolTip = "拖动调整面板大小",
            ShowsPreview = false,
            Focusable = false
        };
        handle.SetResourceReference(BackgroundProperty, "Line");
        handle.MouseEnter += (_, _) => handle.SetResourceReference(BackgroundProperty, "AccentLine");
        handle.MouseLeave += (_, _) => handle.SetResourceReference(BackgroundProperty, "Line");
        handle.DragCompleted += (_, e) =>
        {
            double total = (node.Vertical ? ActualHeight : ActualWidth) - divider;
            if (e.Canceled || total <= 0)
            {
                return;
            }

            double length = node.Vertical ? RowDefinitions[0].ActualHeight : ColumnDefinitions[0].ActualWidth;
            resized(length / total);
        };
        if (node.Vertical)
        {
            RowDefinitions.Add(new RowDefinition { Height = ratio, MinHeight = a.Height });
            RowDefinitions.Add(new RowDefinition { Height = new GridLength(divider) });
            RowDefinitions.Add(new RowDefinition { Height = rest, MinHeight = b.Height });
            SetRow(handle, 1);
            SetRow(second, 2);
        }
        else
        {
            ColumnDefinitions.Add(new ColumnDefinition { Width = ratio, MinWidth = a.Width });
            ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(divider) });
            ColumnDefinitions.Add(new ColumnDefinition { Width = rest, MinWidth = b.Width });
            SetColumn(handle, 1);
            SetColumn(second, 2);
        }
        Children.Add(first);
        Children.Add(second);
        Children.Add(handle);
    }
}
