using Avalonia.Automation;
using Avalonia.Interactivity;

namespace DanmakuLite.Desktop.Views.Workspace;

internal sealed class PaneSplit : Grid
{
    private readonly bool _rows;
    private readonly Action<double> _save;
    private double _savedRatio;
    private bool _dragging;
    private Key? _adjusting;

    internal PaneSplit(PaneNode branch, Control first, Control second, FeedGroup available, Action<double> save)
    {
        _rows = branch.Vertical;
        _save = save;
        _savedRatio = branch.Ratio;
        (PaneNode a, PaneNode b) = branch.Branches();
        PaneSize minA = WorkspaceViewport.Minimum(a, available);
        PaneSize minB = WorkspaceViewport.Minimum(b, available);
        GridLength divider = new(WorkspaceViewport.Divider);
        GridSplitter splitter = CreateDivider();
        if (_rows)
        {
            RowDefinitions.Add(new RowDefinition { MinHeight = minA.Height });
            RowDefinitions.Add(new RowDefinition(divider));
            RowDefinitions.Add(new RowDefinition { MinHeight = minB.Height });
            SetRow(splitter, 1);
            SetRow(second, 2);
        }
        else
        {
            ColumnDefinitions.Add(new ColumnDefinition { MinWidth = minA.Width });
            ColumnDefinitions.Add(new ColumnDefinition(divider));
            ColumnDefinitions.Add(new ColumnDefinition { MinWidth = minB.Width });
            SetColumn(splitter, 1);
            SetColumn(second, 2);
        }
        ApplyRatio(_savedRatio);
        Children.Add(first);
        Children.Add(splitter);
        Children.Add(second);
    }

    private GridSplitter CreateDivider()
    {
        string axis = _rows ? "上下" : "左右";
        GridSplitter handle = new()
        {
            ResizeDirection = _rows ? GridResizeDirection.Rows : GridResizeDirection.Columns,
            ResizeBehavior = GridResizeBehavior.PreviousAndNext,
            ShowsPreview = false,
            KeyboardIncrement = 4,
            Focusable = true
        };
        ToolTip.SetTip(handle, $"{axis}拖动调整大小 · 双击或 Home 均分 · 方向键微调");
        AutomationProperties.SetName(handle, $"调整{axis}面板大小");
        AutomationProperties.SetHelpText(handle, $"{axis}方向键微调，Home 键均分");
        handle.AddHandler(PointerPressedEvent, OnDividerPressed, RoutingStrategies.Tunnel);
        handle.DragStarted += (_, _) => _dragging = true;
        handle.DragCompleted += (_, _) =>
        {
            _dragging = false;
            SaveRatio();
        };
        handle.AddHandler(KeyDownEvent, OnDividerKeyDown, RoutingStrategies.Tunnel);
        handle.KeyUp += (_, e) =>
        {
            if (e.Key == _adjusting)
            {
                FinishAdjustment();
            }
        };
        handle.LostFocus += (_, _) => FinishAdjustment();
        return handle;
    }

    private void OnDividerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.GetCurrentPoint(this).Properties.PointerUpdateKind != PointerUpdateKind.LeftButtonPressed)
        {
            e.Handled = true;
            return;
        }
        if (e.ClickCount == 2)
        {
            e.Handled = true;
            Equalize();
        }
    }

    private void OnDividerKeyDown(object? sender, KeyEventArgs e)
    {
        if (_dragging)
        {
            // GridSplitter 会在 Esc 或失焦时还原拖动前的星号权重。
            return;
        }
        if (e.Key == Key.Home)
        {
            e.Handled = true;
            Equalize();
        }
        else if (_rows ? e.Key is Key.Up or Key.Down : e.Key is Key.Left or Key.Right)
        {
            _adjusting = e.Key;
        }
    }

    private void FinishAdjustment()
    {
        if (_adjusting != null)
        {
            _adjusting = null;
            SaveRatio();
        }
    }

    private void Equalize()
    {
        _adjusting = null;
        ApplyRatio(0.5);
        SaveRatio();
    }

    private void SaveRatio()
    {
        // 按键松开时下一帧可能还没排版，直接读取分隔线写入的权重。
        double first = _rows ? RowDefinitions[0].Height.Value : ColumnDefinitions[0].Width.Value;
        double second = _rows ? RowDefinitions[2].Height.Value : ColumnDefinitions[2].Width.Value;
        if (first + second <= 0)
        {
            return;
        }
        double ratio = first / (first + second);
        if (_savedRatio != ratio)
        {
            _savedRatio = ratio;
            _save(ratio);
        }
    }

    private void ApplyRatio(double ratio)
    {
        GridLength first = new(ratio, GridUnitType.Star);
        GridLength second = new(1 - ratio, GridUnitType.Star);
        if (_rows)
        {
            RowDefinitions[0].Height = first;
            RowDefinitions[2].Height = second;
        }
        else
        {
            ColumnDefinitions[0].Width = first;
            ColumnDefinitions[2].Width = second;
        }
    }
}
