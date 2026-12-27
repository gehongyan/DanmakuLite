namespace DanmakuLite.Desktop.Views.Workspace;

internal sealed class PaneSplit : Grid
{
    internal PaneSplit(PaneNode branch, Control first, Control second, FeedGroup available, Action<double> save)
    {
        (PaneNode a, PaneNode b) = branch.Branches();
        PaneSize minA = WorkspaceViewport.Minimum(a, available);
        PaneSize minB = WorkspaceViewport.Minimum(b, available);
        bool vertical = branch.Vertical;
        GridLength initial = new(branch.Ratio, GridUnitType.Star);
        GridLength remainder = new(1 - branch.Ratio, GridUnitType.Star);
        GridLength divider = new(WorkspaceViewport.Divider);
        GridSplitter splitter = new()
        {
            ResizeDirection = vertical ? GridResizeDirection.Rows : GridResizeDirection.Columns,
            ResizeBehavior = GridResizeBehavior.PreviousAndNext,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch,
            ShowsPreview = false,
            Background = Brushes.Transparent,
            Focusable = true
        };
        ToolTip.SetTip(splitter, "拖动调整面板大小");
        if (vertical)
        {
            RowDefinitions.Add(new RowDefinition(initial) { MinHeight = minA.Height });
            RowDefinitions.Add(new RowDefinition(divider));
            RowDefinitions.Add(new RowDefinition(remainder) { MinHeight = minB.Height });
            SetRow(splitter, 1);
            SetRow(second, 2);
        }
        else
        {
            ColumnDefinitions.Add(new ColumnDefinition(initial) { MinWidth = minA.Width });
            ColumnDefinitions.Add(new ColumnDefinition(divider));
            ColumnDefinitions.Add(new ColumnDefinition(remainder) { MinWidth = minB.Width });
            SetColumn(splitter, 1);
            SetColumn(second, 2);
        }
        Children.Add(first);
        Children.Add(splitter);
        Children.Add(second);
        Border line = new() { IsHitTestVisible = false };
        line.Bind(Border.BackgroundProperty, line.GetResourceObservable("Line"));
        if (vertical)
        {
            line.Height = 1;
            SetRow(line, 1);
        }
        else
        {
            line.Width = 1;
            SetColumn(line, 1);
        }
        Children.Add(line);

        void SaveRatio()
        {
            double length = (vertical ? Bounds.Height : Bounds.Width) - WorkspaceViewport.Divider;
            if (length > 0)
            {
                save((vertical ? first.Bounds.Height : first.Bounds.Width) / length);
            }
        }
        splitter.DragCompleted += (_, _) => SaveRatio();
        splitter.KeyUp += (_, _) => SaveRatio();
        splitter.PointerEntered += (_, _) => line.Background = Palette.Current.Mint;
        splitter.PointerExited += (_, _) => line.Background = Palette.Current.Line;
    }
}
