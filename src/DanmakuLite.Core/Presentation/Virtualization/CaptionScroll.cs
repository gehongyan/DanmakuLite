using System.Diagnostics;

namespace DanmakuLite.Presentation.Virtualization;

// 字幕行高随识别和翻译而变，按真实像素偏移滚动。两端保留各自的虚拟化列表和帧调度。
internal sealed class CaptionScroll
{
    private ScrollTransition _transition;
    private long _started;
    private int _wheelDirection;
    private long? _first;
    private int _count;
    private int _appended;
    private (long Id, double Top)? _review;

    internal bool Active => _started != 0;
    internal bool Restoring { get; private set; }
    internal double Target { get; private set; }

    // 历史已满时，删掉首行再追加等高的一句不会触发滚动范围变化。草稿定稿只删首行，
    // 此时句数减少，不应重复滚入。只计算新增且仍在视口内的行高。
    internal bool Observe(long? first, int count, bool following)
    {
        if (count == 0)
        {
            Reset();
            return false;
        }
        if (!following)
        {
            _appended = 0;
            Restoring |= first > _first && _review.HasValue && !Active;
        }
        else
        {
            _review = null;
            Restoring = false;
            if (first > _first)
            {
                int removed = (int)Math.Min(_count, first.Value - _first.Value);
                _appended = Math.Min(count, _appended + Math.Max(0, count - _count + removed));
            }
        }
        _first = first;
        _count = count;
        return _appended > 0;
    }

    internal void Remember(long id, double top) => _review = (id, top);

    // 虚拟列表删掉首行后，原偏移对应的是下一句。重新测量同一句的位置，只补偿实际差值。
    internal double Restore(double offset, Func<int, double?> rowTop)
    {
        Restoring = false;
        if (_review is not { } anchor || _first is not { } first)
        {
            return offset;
        }
        long index = anchor.Id - first;
        if (index < 0)
        {
            _review = null;
            return 0;
        }
        return index < _count && rowTop((int)index) is { } top
            ? Math.Max(0, offset + top - anchor.Top)
            : offset;
    }

    internal double FollowStart(double offset, double maximum, Func<int, double> rowHeight)
    {
        if (_appended == 0)
        {
            return offset;
        }
        double start = maximum;
        for (int i = 1; i <= _appended && start > 0; i++)
        {
            double height = rowHeight(_count - i);
            if (height <= 0)
            {
                break;
            }
            start -= height;
        }
        if (Active)
        {
            // 连续替换等高行时目标不变，但上一帧仍有未滚完的距离。
            start -= Math.Max(0, Target - offset);
            Stop();
        }
        _appended = 0;
        return Math.Clamp(offset, 0, Math.Max(0, start));
    }

    internal void Wheel(double offset, double maximum, double viewport, double scale, double delta, int lines)
    {
        _appended = 0;
        // 同向滚动累加格数，反向时从当前屏幕位置立即折返。
        int direction = Math.Sign(delta);
        double start = Active && direction == _wheelDirection ? Target : offset;
        double step = lines > 0 ? lines * 16d : viewport;
        double target = Math.Clamp(start - delta * step, 0, maximum);
        Move(offset, target, viewport, scale, true);
        _wheelDirection = direction;
    }

    internal void Move(double offset, double target, double viewport, double scale, bool animate)
    {
        if (Active && animate && target == Target)
        {
            return;
        }

        Stop();
        Target = target;
        if (!animate || viewport <= 0 || Math.Abs(target - offset) < 1)
        {
            return;
        }

        // 从很早的记录回到实时只滚动最后一屏，不逐条创建中间的历史记录。
        double distance = Math.Clamp(target - offset, -viewport, viewport);
        _transition = new ScrollTransition(distance, scale, false, 0, TimeSpan.Zero);
        _started = Stopwatch.GetTimestamp();
    }

    internal double Next(bool enabled)
    {
        if (enabled && Active)
        {
            double remaining = _transition.At(Stopwatch.GetElapsedTime(_started).TotalMilliseconds);
            if (remaining != 0)
            {
                return Target - remaining;
            }
        }

        Stop();
        return Target;
    }

    internal void Stop()
    {
        _started = 0;
        _wheelDirection = 0;
        Restoring = false;
    }

    internal void Reset()
    {
        Stop();
        _first = null;
        _count = _appended = 0;
        _review = null;
    }
}
