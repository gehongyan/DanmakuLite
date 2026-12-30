using Avalonia.Automation;
using DanmakuLite.Desktop.Rendering;
using DanmakuLite.Presentation;

namespace DanmakuLite.Desktop.Views.Feed;

// 进场预览使用同一个图文绘制器，进场条隐藏或更换用户时释放旧图。
internal sealed class WealthIcon : Control
{
    private RowHost? _rows;
    private WealthRun? _run;
    private int _level;
    private bool _attached;

    static WealthIcon()
    {
        WidthProperty.OverrideDefaultValue<WealthIcon>(MessageMetrics.WealthWidth);
        HeightProperty.OverrideDefaultValue<WealthIcon>(MessageMetrics.WealthHeight);
        MarginProperty.OverrideDefaultValue<WealthIcon>(new Thickness(0, 0, MessageMetrics.WealthGap, 0));
        VerticalAlignmentProperty.OverrideDefaultValue<WealthIcon>(VerticalAlignment.Center);
        IsVisibleProperty.OverrideDefaultValue<WealthIcon>(false);
    }

    internal WealthIcon()
    {
        AttachedToVisualTree += (_, _) =>
        {
            _attached = true;
            Refresh();
        };
        DetachedFromVisualTree += (_, _) =>
        {
            _attached = false;
            Refresh();
        };
    }

    internal void Show(RowHost rows, int level)
    {
        if (_level == level && _rows == rows)
        {
            return;
        }

        _rows = rows;
        _level = level;
        IsVisible = level > 0;
        if (IsVisible)
        {
            Ui.Hint(this, $"消费等级 {level} 级");
        }
        else
        {
            ClearValue(AutomationProperties.NameProperty);
            ToolTip.SetTip(this, null);
        }
        Refresh();
    }

    private void Refresh()
    {
        _run?.Dispose();
        _run = _attached && _rows != null && _level > 0
            ? new WealthRun(_level, _rows.Font, _rows.Images, InvalidateVisual)
            : null;
        InvalidateVisual();
    }

    public override void Render(DrawingContext context) => _run?.Draw(context, default);
}
