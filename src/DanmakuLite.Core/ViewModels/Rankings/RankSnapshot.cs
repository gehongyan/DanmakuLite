using System.Collections.ObjectModel;

namespace DanmakuLite.ViewModels.Rankings;

// 只有继续翻页时原地追加，刷新首页时交给列表一份新快照。
internal sealed class RankSnapshot(long timestamp)
{
    private readonly HashSet<int> _positions = [];
    private readonly HashSet<long> _users = [];

    internal ObservableCollection<RankEntry> Items { get; } = [];
    internal long Timestamp { get; } = timestamp;
    internal long? Total { get; private set; }
    internal int Page { get; private set; }
    internal bool HasMore { get; private set; }

    internal void Append(RoomRankPage page)
    {
        int before = Items.Count;
        foreach (RankEntry row in page.Items)
        {
            // 在线名单可能在翻页期间发生变化。匿名成员只按名次去重。
            if (_positions.Contains(row.Rank) || row.UserId > 0 && !_users.Add(row.UserId))
            {
                continue;
            }

            _positions.Add(row.Rank);
            Items.Add(row);
        }

        Page++;
        Total = page.Total;
        HasMore = page.HasMore && Items.Count > before && (Total == null || Items.Count < Total);
    }
}
