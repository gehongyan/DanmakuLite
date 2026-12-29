using DanmakuLite.Presentation.Virtualization;

namespace DanmakuLite.Desktop.Controls.Virtualization;

// 保留紧邻视口、仍会出现在过渡画面里的旧行。只使用现有容器，不为动画额外创建或测量消息。
internal sealed class ScrollRows(FeedViewport<Control> view)
{
    private int _first;
    private int _end;
    private double _top;

    internal bool Any => _first < _end;
    internal bool Contains(int index) => index >= _first && index < _end;
    internal void Clear() => _first = _end = 0;

    internal double BottomOf(int index)
    {
        double bottom = view.Top;
        for (int i = view.First; i < view.End && i <= index; i++)
        {
            bottom += view[i].Height;
        }
        return bottom;
    }

    internal double Reserve(double distance, double viewportHeight, FeedRow<Control>? previous)
    {
        if (distance > 0)
        {
            _top = view.Top;
            // 一批消息超过一屏时，直接把上一屏末行接到新视口上沿。中间跳过的行无需生成。
            _first = _end = previous is { Index: >= 0 } ? Math.Min(previous.Index + 1, view.First) : view.First;
            while (_top + distance > 0 && _first > 0 && view[_first - 1].Container != null)
            {
                _top -= view[--_first].Height;
            }
            return Math.Min(distance, Math.Max(0, -_top));
        }

        _top = BottomOf(view.End - 1);
        double bottom = _top;
        _first = _end = view.End;
        while (bottom + distance < viewportHeight && _end < view.Count && view[_end].Container != null)
        {
            bottom += view[_end++].Height;
        }
        return Math.Max(distance, Math.Min(0, viewportHeight - bottom));
    }

    internal void Arrange(double width)
    {
        double y = _top;
        for (int i = _first; i < _end; i++)
        {
            FeedRow<Control> row = view[i];
            row.Container?.Arrange(new Rect(0, y, width, row.Height));
            y += row.Height;
        }
    }
}
