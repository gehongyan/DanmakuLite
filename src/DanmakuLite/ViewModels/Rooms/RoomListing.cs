using System.Collections.ObjectModel;
using DanmakuLite.Bilibili.Rooms;
using DanmakuLite.Models;

namespace DanmakuLite.ViewModels.Rooms;

internal sealed class RoomListing(string keyword = "")
{
    private readonly Dictionary<long, Room> _rooms = [];
    private int? _expectedLive;
    private bool _hasNextPage = true;
    private bool _deferOffline;
    public ObservableCollection<RoomItem> Items { get; } = [];
    public string Keyword { get; } = keyword;
    public int NextPage { get; private set; } = 1;
    public int LiveCount { get; private set; }
    public bool NeedsMoreLive { get; private set; }
    public bool HasMore => _hasNextPage || _deferOffline;
    public bool IsSearch => Keyword.Length > 0;

    public void Append(RoomPage page, AppSettings settings, long current)
    {
        int before = LiveCount;
        foreach (Room room in page.Items)
        {
            if (!_rooms.TryAdd(room.RoomId, room))
            {
                // 翻页时主播可能刚开播。允许未开播升级为直播，重复的直播只计一次。
                if (IsSearch || !room.IsLive || _rooms[room.RoomId].IsLive)
                {
                    continue;
                }

                _rooms[room.RoomId] = room;
            }
            if (room.IsLive)
            {
                LiveCount++;
            }
        }
        if (!IsSearch && (NextPage == 1 || NeedsMoreLive))
        {
            _expectedLive = page.LiveCount ?? _expectedLive;
            // 优先使用平台的在播总数。缺少统计时只跟进全在播页，无新增直播时停止自动翻页。
            NeedsMoreLive = page.HasMore && LiveCount > before &&
                (_expectedLive is { } total && total >= LiveCount
                    ? LiveCount < total
                    : page.Items.All(room => room.IsLive));
            _deferOffline = LiveCount > 0 && _rooms.Count > LiveCount;
        }
        NextPage++;
        _hasNextPage = page.HasMore;
        Update(settings, current);
    }

    public bool RevealOffline(AppSettings settings, long current)
    {
        if (!_deferOffline || NeedsMoreLive)
        {
            return false;
        }

        _deferOffline = false;
        Update(settings, current);
        return true;
    }

    public void Update(AppSettings settings, long current)
    {
        // 混合页的未开播房间留在本地，首次下拉时直接展示，不重复请求。
        IEnumerable<Room> following = _deferOffline ? _rooms.Values.Where(room => room.IsLive) : _rooms.Values;
        IEnumerable<Room> rooms = IsSearch
            ? _rooms.Values.OrderByDescending(room => room.Name.Equals(Keyword, StringComparison.OrdinalIgnoreCase))
            : RoomSearch.Filter(following, "", settings.Stars, settings.Recent, settings.Visits);
        int index = 0;
        foreach (Room room in rooms)
        {
            RoomItem item = new(room, settings.Stars.Contains(room.RoomId), room.RoomId == current);
            if (index == Items.Count)
            {
                Items.Add(item);
            }
            else if (!item.Equals(Items[index]))
            {
                // 相同内容不替换集合项，避免列表重建当前行和重新请求头像。
                Items[index] = item;
            }
            index++;
        }
    }
}
