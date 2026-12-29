using DanmakuLite.Views.Toolbar;

namespace DanmakuLite.Desktop.Shell;

internal sealed class HeaderSurface : Panel
{
    private const double Gap = 10;
    private const double FadeWidth = 28;
    private const double MinimumVisibleWidth = 42;
    private readonly Control _title;
    private readonly Border _details;
    private readonly ShortcutStrip _actions;

    internal HeaderSurface(Control title, Border details, ShortcutStrip actions)
    {
        _title = title;
        _details = details;
        _actions = actions;
        Children.AddRange([title, details, actions]);
        actions.ButtonsChanged += InvalidateMeasure;
        actions.RevealChanged += UpdateFade;
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        double width = availableSize.Width;
        double gap = _actions.HasActions ? Gap : 0;
        double minimum = _actions.HasActions ? gap + ShortcutLayout.HintWidth : 0;
        _title.Measure(new Size(Math.Max(0, width - minimum), availableSize.Height));
        double free = Math.Max(0, width - _title.DesiredSize.Width - gap);
        _actions.Fit(width, free);
        _actions.Measure(new Size(_actions.ExpandedWidth, 30));
        double details = Math.Max(0, free - _actions.RestingWidth);
        _details.IsVisible = details >= 108 && _details.Tag is true;
        _details.Measure(new Size(details, availableSize.Height));
        double required = _title.DesiredSize.Width + _details.DesiredSize.Width + gap + _actions.RestingWidth;
        double height = Math.Max(_title.DesiredSize.Height, _details.DesiredSize.Height);
        return new Size(Math.Min(width, required), Math.Max(height, _actions.HasActions ? 30 : 0));
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        double width = _title.DesiredSize.Width;
        double gap = _actions.HasActions ? Gap : 0;
        double details = Math.Max(0, finalSize.Width - width - gap - _actions.RestingWidth);
        _title.Arrange(new Rect(0, 0, width, finalSize.Height));
        _details.Arrange(new Rect(width, 0, details, finalSize.Height));
        double actionWidth = _actions.ExpandedWidth;
        _actions.Arrange(new Rect(finalSize.Width - actionWidth, 0, actionWidth, finalSize.Height));
        UpdateFade();
        return finalSize;
    }

    private void UpdateFade()
    {
        // 只在终点判断能否保留头像，动画途中不能突然切掉剩下的半张头像。
        double edge = _actions.Expanded ? _actions.Bounds.Left : double.PositiveInfinity;
        if (edge < MinimumVisibleWidth)
        {
            edge = 0;
        }
        ITransform? movement = _actions.Clip?.Transform;
        Fade(_title, edge, movement);
        Fade(_details, edge - _details.Bounds.X, movement);
    }

    private static void Fade(Control element, double edge, ITransform? movement)
    {
        if (!element.IsVisible || edge >= element.Bounds.Width)
        {
            element.OpacityMask = null;
            element.IsHitTestVisible = true;
            return;
        }

        // 只对标题做透明度遮罩，保持半透明窗体本身的颜色和透明度。
        if (element.OpacityMask is not LinearGradientBrush mask)
        {
            mask = new LinearGradientBrush
            {
                GradientStops = { new GradientStop(Colors.Black, 0), new GradientStop(Colors.Transparent, 1) }
            };
            element.OpacityMask = mask;
        }
        mask.StartPoint = new RelativePoint(edge - FadeWidth, 0, RelativeUnit.Absolute);
        mask.EndPoint = new RelativePoint(edge, 0, RelativeUnit.Absolute);
        mask.Transform = movement;
        element.IsHitTestVisible = edge > 0;
    }
}
