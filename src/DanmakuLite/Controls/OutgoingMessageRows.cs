using DanmakuLite.ViewModels;

namespace DanmakuLite.Controls;

// 一批跨过整屏时，虚拟列表不会生成两个视口之间的行。
// 仅在视口外排列原来可见的行，让上一屏和最新一屏首尾相接，不补建中间的历史。
internal sealed class OutgoingMessageRows(MessageStackPanel panel)
{
    private readonly Dictionary<ListBoxItem, (ChatLine Line, double Top)> _rows = [];
    private long _sequence;
    private double _bottom;

    internal void Capture(ChatLine last, double offset, double bottom)
    {
        _rows.Clear();
        _sequence = last.Sequence;
        _bottom = bottom;
        int count = VisualTreeHelper.GetChildrenCount(panel);
        for (int i = 0; i < count; i++)
        {
            if (VisualTreeHelper.GetChild(panel, i) is ListBoxItem { DataContext: ChatLine line } row)
            {
                double top = VisualTreeHelper.GetOffset(row).Y + offset;
                if (top + row.ActualHeight > 0 && top < bottom && line.Sequence <= _sequence)
                {
                    _rows.Add(row, (line, top));
                }
            }
        }
    }

    internal bool Contains(UIElement row) => row is ListBoxItem item
        && _rows.TryGetValue(item, out var entry) && ReferenceEquals(entry.Line, item.DataContext);

    internal double Arrange()
    {
        if (_rows.Count == 0)
        {
            return 0;
        }

        double top = double.PositiveInfinity;
        int count = VisualTreeHelper.GetChildrenCount(panel);
        for (int i = 0; i < count; i++)
        {
            if (VisualTreeHelper.GetChild(panel, i) is ListBoxItem { DataContext: ChatLine line } row
                && line.Sequence > _sequence && row.IsVisible)
            {
                top = Math.Min(top, VisualTreeHelper.GetOffset(row).Y);
            }
        }
        if (!double.IsFinite(top) || top > 0)
        {
            return 0;
        }

        double distance = _bottom - top;
        foreach (var (row, entry) in _rows)
        {
            if (ReferenceEquals(row.DataContext, entry.Line) && VisualTreeHelper.GetParent(row) == panel)
            {
                Vector position = VisualTreeHelper.GetOffset(row);
                row.Arrange(new Rect(position.X, entry.Top - distance, row.ActualWidth, row.ActualHeight));
            }
        }
        return distance;
    }

    internal void Clear() => _rows.Clear();
}
