namespace DanmakuLite.Presentation.Virtualization;

// 使用 DIP 滚动。跟随时以列表尾部为锚点，回看时记录第一行和它相对视口的纵坐标。
internal sealed class FeedViewport<T> where T : class
{
    private readonly List<FeedRow<T>> _rows = [];
    private double _width;
    private bool _follow = true;

    internal FeedRow<T> this[int index] => _rows[index];
    internal int Count => _rows.Count;
    internal int First { get; private set; }
    internal int End { get; private set; }
    internal double Top { get; private set; }
    internal double Extent { get; private set; }
    internal double Offset { get; private set; }

    internal void Reset(int count)
    {
        _rows.Clear();
        First = End = 0;
        Top = Extent = Offset = 0;
        _follow = true;
        Insert(0, count);
    }

    internal void Insert(int index, int count)
    {
        if (index <= First && First < Count)
        {
            First += count;
        }
        for (int i = 0; i < count; i++)
        {
            _rows.Insert(index + i, new FeedRow<T>());
        }
        Extent += FeedRow<T>.EstimatedHeight * count;
    }

    internal void Remove(int index, int count)
    {
        for (int i = index; i < index + count; i++)
        {
            Extent -= _rows[i].Height;
        }
        _rows.RemoveRange(index, count);
        if (index < First)
        {
            First -= Math.Min(count, First - index);
        }
    }

    internal void Follow() => _follow = true;

    internal void JumpTo(int index)
    {
        _follow = index == Count - 1;
        First = index;
        Top = 0;
    }

    internal void ScrollTo(double offset, double height)
    {
        double limit = Math.Max(0, Extent - height);
        offset = Math.Clamp(offset, 0, limit);
        _follow = offset == limit;
        if (!_follow)
        {
            // 小步滚动沿用现有锚点，跨页跳转才用缓存高度定位。
            double distance = offset - Offset;
            if (offset == 0 || Math.Abs(distance) >= height)
            {
                First = 0;
                Top = -offset;
            }
            else
            {
                Top -= distance;
            }
        }
        Offset = offset;
    }

    internal void Layout(double width, double height, Func<int, double> measure)
    {
        if (_width != width)
        {
            bool partial = !_follow && First < Count && Top < 0 && Top + _rows[First].Height > 0;
            _width = width;
            Extent = Count * FeedRow<T>.EstimatedHeight;
            foreach (FeedRow<T> row in _rows)
            {
                row.Height = FeedRow<T>.EstimatedHeight;
            }
            // 回看时首行可能只露出一部分。按估算高度跳过它会丢掉当前阅读位置。
            if (partial && Top + MeasureRow(First, measure) <= 0)
            {
                Top = 0;
            }
        }

        if (!_follow)
        {
            // 跨页时直接跳过视口上方的记录，无需创建这些行的控件。
            while (First < Count && Top + _rows[First].Height <= 0)
            {
                Top += _rows[First++].Height;
            }

            FillAbove(measure);
            double bottom = Top;
            End = First;
            while (End < Count && bottom < height)
            {
                bottom += MeasureRow(End++, measure);
            }

            if (bottom > height || End < Count)
            {
                Offset = -Top;
                for (int i = 0; i < First; i++)
                {
                    Offset += _rows[i].Height;
                }
                return;
            }
            _follow = true;
        }

        First = End = Count;
        Top = height;
        FillAbove(measure);
        Offset = Math.Max(0, Extent - height);
    }

    private void FillAbove(Func<int, double> measure)
    {
        while (First > 0 && Top > 0)
        {
            Top -= MeasureRow(--First, measure);
        }
        Top = Math.Min(Top, 0);
    }

    private double MeasureRow(int index, Func<int, double> measure)
    {
        FeedRow<T> row = _rows[index];
        double height = measure(index);
        Extent += height - row.Height;
        row.Height = height;
        return height;
    }
}
