using System.Collections.ObjectModel;

namespace DanmakuLite.Services.Rooms;

// 续页只追加新项。列表控件始终持有同一集合，已实现的行和滚动位置不因后续批次到达而重建。
internal sealed class MedalCatalog(long anchorId)
{
    private readonly Dictionary<long, OwnedMedal> _items = [];
    private readonly ObservableCollection<OwnedMedal> _visible = [];
    private string _filter = "";

    internal IReadOnlyList<OwnedMedal> Visible => _visible;
    internal MedalCursor? Next { get; private set; }
    internal string Query { get; private set; } = "";

    internal void Replace(MedalPage page)
    {
        _items.Clear();
        _visible.Clear();
        Append(page with
        {
            Items = page.Items.OrderByDescending(item => item.AnchorId == anchorId)
                .ThenByDescending(item => item.Worn).ToArray()
        });
    }

    internal void Append(MedalPage page)
    {
        int count = _items.Count;
        foreach (OwnedMedal item in page.Items)
        {
            if (_items.TryAdd(item.Id, item) && Matches(item))
            {
                _visible.Add(item);
            }
        }

        Next = count == _items.Count ? null : page.Next;
    }

    internal void Search(string query)
    {
        Query = query;
        string filter = query.Trim();
        if (string.Equals(_filter, filter, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        _filter = filter;
        _visible.Clear();
        foreach (OwnedMedal item in _items.Values.Where(Matches))
        {
            _visible.Add(item);
        }
    }

    internal bool Contains(OwnedMedal item) =>
        _items.TryGetValue(item.Id, out OwnedMedal? known) && ReferenceEquals(item, known);

    internal long AnchorOf(long id) => _items.TryGetValue(id, out OwnedMedal? item) ? item.AnchorId : 0;

    internal long WornId(RoomMedals current)
    {
        if (current.WornId > 0 || current.WornAnchorId == 0)
        {
            return current.WornId;
        }

        return _items.Values.FirstOrDefault(item => item.AnchorId == current.WornAnchorId)?.Id ?? 0;
    }

    internal void UpdateWorn(long wornId)
    {
        foreach (OwnedMedal item in _items.Values.Where(item => item.Worn != (item.Id == wornId)).ToArray())
        {
            OwnedMedal updated = item with { Worn = item.Id == wornId };
            _items[item.Id] = updated;
            int index = _visible.IndexOf(item);
            if (index >= 0)
            {
                _visible[index] = updated;
            }
        }
    }

    private bool Matches(OwnedMedal item) =>
        _filter.Length == 0 || item.Badge.Name.Contains(_filter, StringComparison.OrdinalIgnoreCase)
        || item.AnchorName.Contains(_filter, StringComparison.OrdinalIgnoreCase);
}
