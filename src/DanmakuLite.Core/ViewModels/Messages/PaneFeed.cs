using System.Collections.ObjectModel;
using DanmakuLite.Models.Layout;

namespace DanmakuLite.ViewModels.Messages;

// 一栏保留一份实际显示的记录和一份本轮快照。暂停时只删失效行，恢复后一次追到最新。
internal sealed class PaneFeed(FeedGroup groups)
{
    private const int ReplaceThreshold = 32;
    private bool _paused;
    private bool _jumpToEnd;
    private long _last;

    internal FeedGroup Groups { get; } = groups;
    internal ObservableCollection<ChatLine> Items { get; private set; } = [];
    internal List<ChatLine> Snapshot { get; } = [];
    internal List<ChatLine> Pinned { get; } = [];
    internal int UnreadCount { get; set; }

    internal bool Paused
    {
        get => _paused;
        set
        {
            if (_paused && !value)
            {
                _jumpToEnd = true;
            }

            _paused = value;
        }
    }

    internal bool IsWaiting(ChatLine line) => Paused && line.Sequence > _last;

    // 恢复暂停时先追到最新，下一批才是可以平滑跟随的新记录。
    internal ChatLine? FollowingTail => !Paused && !_jumpToEnd && Items.Count > 0 ? Items[^1] : null;

    internal void BeginSnapshot()
    {
        Snapshot.Clear();
        Pinned.Clear();
        UnreadCount = 0;
    }

    internal void Clear()
    {
        _paused = false;
        _jumpToEnd = false;
        _last = 0;
        Items.Clear();
        BeginSnapshot();
    }

    // 返回值只表示是否应跟随滚动。暂停时撤回会修改集合，但不应滚动。
    internal bool Synchronize(HashSet<string>? recalled, Action<ChatLine>? translate, bool onlyUnread)
    {
        if (Paused)
        {
            RemoveExpired(recalled, onlyUnread);
            return false;
        }

        if (!_jumpToEnd && MatchesSnapshot())
        {
            return false;
        }

        _jumpToEnd = false;

        bool disjoint = Items.Count == 0 || Snapshot.Count == 0 || Items[^1].Sequence < Snapshot[0].Sequence;
        if (disjoint && Snapshot.Count >= ReplaceThreshold)
        {
            // 切换标签或重排时直接绑定整份历史，避免逐条通知 WPF 创建和更新集合视图。
            Items = new ObservableCollection<ChatLine>(Snapshot);
            if (translate != null)
            {
                foreach (ChatLine line in Snapshot)
                {
                    if (line.Sequence > _last)
                    {
                        translate(line);
                    }
                }
            }
        }
        else
        {
            if (disjoint && Items.Count != 0)
            {
                Items.Clear();
            }
            else
            {
                RemoveExpired(recalled, matchSnapshot: true);
            }

            InsertMissing(translate);
        }

        _last = Snapshot.Count == 0 ? 0 : Snapshot[^1].Sequence;
        return true;
    }

    private bool MatchesSnapshot()
    {
        if (Items.Count != Snapshot.Count)
        {
            return false;
        }

        // 本批新增和删除数相同、末行未变时，中间的未读项仍然可能不同。
        for (int i = Items.Count - 1; i >= 0; i--)
        {
            if (!ReferenceEquals(Items[i], Snapshot[i]))
            {
                return false;
            }
        }

        return true;
    }

    private void RemoveExpired(HashSet<string>? recalled, bool matchSnapshot)
    {
        // 两边按序号递增，一次倒序遍历即可剔除撤回和过期的消息。
        int index = Snapshot.Count - 1;
        for (int i = Items.Count - 1; i >= 0; i--)
        {
            ChatLine line = Items[i];
            if (matchSnapshot)
            {
                while (index >= 0 && Snapshot[index].Sequence > line.Sequence)
                {
                    index--;
                }

                if (index >= 0 && ReferenceEquals(Snapshot[index], line))
                {
                    continue;
                }
            }
            else if (!line.Entry.IsInvalidated && (line.Id == null || recalled?.Contains(line.Id) != true))
            {
                continue;
            }

            Items.RemoveAt(i);
        }
    }

    private void InsertMissing(Action<ChatLine>? translate)
    {
        // 恢复未读时可能在历史中间补回一行，按原序插入，不重复翻译。
        for (int i = 0; i < Snapshot.Count; i++)
        {
            ChatLine line = Snapshot[i];
            if (i < Items.Count && ReferenceEquals(Items[i], line))
            {
                continue;
            }

            Items.Insert(i, line);
            if (line.Sequence > _last)
            {
                translate?.Invoke(line);
            }
        }
    }
}
