using System.Collections.ObjectModel;
using DanmakuLite.Bilibili.Rooms;
using DanmakuLite.Models;

namespace DanmakuLite.ViewModels;

internal sealed class RoomListing(string keyword = "")
{
    private readonly Dictionary<long, Room> _rooms = [];
    public ObservableCollection<RoomItem> Items { get; } = [];
    public string Keyword { get; } = keyword;
    public int NextPage { get; private set; } = 1;
    public bool HasMore { get; private set; } = true;
    public bool IsSearch => Keyword.Length > 0;

    public void Append(RoomPage page, AppSettings settings, long current)
    {
        foreach (var room in page.Items) _rooms.TryAdd(room.RoomId, room);
        NextPage++;
        HasMore = page.HasMore;
        Update(settings, current);
    }

    public void Update(AppSettings settings, long current)
    {
        // 优先展示同名主播，其余保留平台顺序。关注列表只对已经加载的房间排序。
        var rooms = IsSearch
            ? _rooms.Values.OrderByDescending(room => room.Name.Equals(Keyword, StringComparison.OrdinalIgnoreCase))
            : RoomSearch.Filter(_rooms.Values, "", settings.Stars, settings.Recent, settings.Visits);
        int index = 0;
        foreach (var room in rooms)
        {
            var item = new RoomItem(room, settings.Stars.Contains(room.RoomId), room.RoomId == current);
            if (index == Items.Count) Items.Add(item);
            else if (Items[index] != item) Items[index] = item;
            index++;
        }
    }
}
