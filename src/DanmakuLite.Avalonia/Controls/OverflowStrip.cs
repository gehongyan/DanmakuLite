using Avalonia.Interactivity;

namespace DanmakuLite.Desktop.Controls;

// 有水平溢出时才展示完整菜单。标题和统计行都可用滚轮横向浏览。
internal sealed class OverflowStrip : UserControl
{
    private readonly ScrollViewer _scroll;
    private readonly Button _more;

    internal OverflowStrip(Control body, string hint, Func<IEnumerable<Control>> items)
    {
        _more = Ui.Icon("\uE712", hint, () => Show(items));
        _more.IsVisible = false;
        _more.Width = 24;
        _more.Height = _more.MinHeight = 24;
        _scroll = Ui.Scroll(body, horizontal: true);
        _scroll.AddHandler(PointerWheelChangedEvent, Scroll, RoutingStrategies.Tunnel);
        _scroll.ScrollChanged += (_, _) => Update();
        Content = Ui.Row("*,Auto", _scroll, _more);
        SizeChanged += (_, _) => Update();
    }

    private void Update()
    {
        _more.IsVisible = _scroll.Extent.Width > Bounds.Width + .5;
    }

    private void Show(Func<IEnumerable<Control>> items) => Ui.OpenMenu(_more, items(), below: true);

    private void Scroll(object? sender, PointerWheelEventArgs e)
    {
        if (_scroll.Extent.Width > _scroll.Viewport.Width && e.Delta.Y != 0)
        {
            _scroll.Offset = new Vector(Math.Clamp(_scroll.Offset.X - e.Delta.Y * 70,
                0, _scroll.Extent.Width - _scroll.Viewport.Width), 0);
            e.Handled = true;
        }
    }
}
