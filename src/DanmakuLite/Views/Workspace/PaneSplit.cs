using System.Windows.Automation;
using DanmakuLite.Models.Layout;

namespace DanmakuLite.Views.Workspace;

internal sealed class PaneSplit : Grid
{
    private readonly bool _rows;
    private readonly Action<double> _resized;
    private double _savedRatio;

    internal PaneSplit(
        PaneNode node,
        FeedGroup available,
        FrameworkElement first,
        FrameworkElement second,
        Action<double> resized)
    {
        _rows = node.Vertical;
        _resized = resized;
        _savedRatio = node.Ratio;
        const double divider = WorkspaceViewport.Divider;
        (PaneNode? firstNode, PaneNode? secondNode) = node.Branches();
        PaneSize a = WorkspaceViewport.Minimum(firstNode, available);
        PaneSize b = WorkspaceViewport.Minimum(secondNode, available);
        GridSplitter handle = CreateDivider();
        if (_rows)
        {
            RowDefinitions.Add(new RowDefinition { MinHeight = a.Height });
            RowDefinitions.Add(new RowDefinition { Height = new GridLength(divider) });
            RowDefinitions.Add(new RowDefinition { MinHeight = b.Height });
            SetRow(handle, 1);
            SetRow(second, 2);
        }
        else
        {
            ColumnDefinitions.Add(new ColumnDefinition { MinWidth = a.Width });
            ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(divider) });
            ColumnDefinitions.Add(new ColumnDefinition { MinWidth = b.Width });
            SetColumn(handle, 1);
            SetColumn(second, 2);
        }
        ApplyRatio(_savedRatio);
        Children.Add(first);
        Children.Add(second);
        Children.Add(handle);
    }

    private GridSplitter CreateDivider()
    {
        string axis = _rows ? "上下" : "左右";
        GridSplitter handle = new()
        {
            ResizeBehavior = GridResizeBehavior.PreviousAndNext,
            ResizeDirection = _rows ? GridResizeDirection.Rows : GridResizeDirection.Columns,
            KeyboardIncrement = 4,
            Focusable = true,
            ToolTip = $"{axis}拖动调整大小 · 双击均分 · 方向键微调"
        };
        handle.SetResourceReference(StyleProperty, "PaneDivider");
        AutomationProperties.SetName(handle, $"调整{axis}面板大小");
        AutomationProperties.SetHelpText(handle, $"{axis}方向键微调，Home 键均分");
        handle.DragCompleted += (_, e) =>
        {
            if (e.Canceled)
            {
                // 实时拖动已经改写行列大小，取消时需要同时恢复画面。
                ApplyRatio(_savedRatio);
            }
            else
            {
                SaveRatio();
            }
        };
        handle.PreviewMouseDoubleClick += (_, e) =>
        {
            if (e.ChangedButton == MouseButton.Left)
            {
                e.Handled = true;
                Equalize();
            }
        };
        AttachKeyboard(handle);
        return handle;
    }

    private void AttachKeyboard(GridSplitter handle)
    {
        // 方向键由 GridSplitter 处理，不触发 DragCompleted。长按后松键或切走焦点时只保存一次。
        Key? adjusting = null;
        void FinishAdjustment()
        {
            if (adjusting != null)
            {
                adjusting = null;
                SaveRatio();
            }
        }

        handle.PreviewKeyDown += (_, e) =>
        {
            if (handle.IsDragging)
            {
                if (e.Key == Key.Escape)
                {
                    e.Handled = true;
                    handle.CancelDrag();
                }
                return;
            }
            if (e.Key == Key.Home)
            {
                e.Handled = true;
                adjusting = null;
                Equalize();
            }
            else if (_rows ? e.Key is Key.Up or Key.Down : e.Key is Key.Left or Key.Right)
            {
                adjusting = e.Key;
            }
        };
        handle.KeyUp += (_, e) =>
        {
            if (e.Key == adjusting)
            {
                FinishAdjustment();
            }
        };
        handle.LostKeyboardFocus += (_, _) => FinishAdjustment();
    }

    private void SaveRatio()
    {
        // 读取分隔线刚刚写入的星号权重，无需强制刷新整个工作台。
        double first = _rows ? RowDefinitions[0].Height.Value : ColumnDefinitions[0].Width.Value;
        double second = _rows ? RowDefinitions[2].Height.Value : ColumnDefinitions[2].Width.Value;
        if (first + second <= 0)
        {
            return;
        }
        double ratio = first / (first + second);
        if (ratio != _savedRatio)
        {
            _savedRatio = ratio;
            _resized(ratio);
        }
    }

    private void Equalize()
    {
        ApplyRatio(0.5);
        SaveRatio();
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
