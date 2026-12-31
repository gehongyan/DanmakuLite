namespace DanmakuLite.Bilibili.Messages.Timeline;

// 回看与撤回分别限长，避免大量普通弹幕挤掉刚到达的撤回通知。
internal sealed class TimelineIdentifiers(int historyCapacity)
{
    private int _limit = Limit(historyCapacity);
    private readonly HashSet<string> _ids = new(StringComparer.Ordinal);
    private readonly Queue<string> _recent = new();
    private readonly HashSet<string> _recalled = new(StringComparer.Ordinal);
    private readonly Queue<string> _recentRecalls = new();
    // 购买项可能比编号更早离开回看窗口。弱引用只用于让暂停中的旧行失效。
    private readonly Dictionary<string, (WeakReference<TimelineEntry> Entry, bool Read)> _purchases =
        new(StringComparer.Ordinal);

    private static int Limit(int capacity) => (int)Math.Min((long)capacity * 4, int.MaxValue);

    internal void Resize(int historyCapacity)
    {
        _limit = Limit(historyCapacity);
        TrimIds();
        TrimRecalls();
    }

    internal bool IsRecalled(string? id) => id != null && _recalled.Contains(id);

    internal HashSet<string> ReadRecalled() => new(_recalled, StringComparer.Ordinal);

    internal bool Recall(string id)
    {
        if (!_recalled.Add(id))
        {
            return false;
        }

        _recentRecalls.Enqueue(id);
        TrimRecalls();
        return true;
    }

    private void TrimRecalls()
    {
        while (_recentRecalls.Count > _limit)
        {
            _recalled.Remove(_recentRecalls.Dequeue());
        }
    }

    internal bool Remember(string id)
    {
        if (!_ids.Add(id))
        {
            return false;
        }

        _recent.Enqueue(id);
        TrimIds();
        return true;
    }

    private void TrimIds()
    {
        while (_recent.Count > _limit)
        {
            string expired = _recent.Dequeue();
            _ids.Remove(expired);
            if (_purchases.Count > 0)
            {
                _purchases.Remove(expired);
            }
        }
    }

    internal void TrackPurchase(string id, TimelineEntry entry) =>
        _purchases.Add(id, (new WeakReference<TimelineEntry>(entry), false));

    internal void SetPurchaseRead(string id, TimelineEntry entry, bool read)
    {
        if (_purchases.TryGetValue(id, out (WeakReference<TimelineEntry> Entry, bool Read) purchase)
            && purchase.Entry.TryGetTarget(out TimelineEntry? original) && ReferenceEquals(original, entry))
        {
            _purchases[id] = (purchase.Entry, read);
        }
    }

    internal bool TakePurchase(string id, out TimelineEntry? entry, out bool read)
    {
        if (_purchases.Remove(id, out (WeakReference<TimelineEntry> Entry, bool Read) purchase))
        {
            purchase.Entry.TryGetTarget(out entry);
            read = purchase.Read;
            return true;
        }

        entry = null;
        read = false;
        return false;
    }
}
