using DanmakuLite.Models.Layout;

namespace DanmakuLite.Views.Workspace;

// 只缓存最近离开的标签。隐藏的列表不参加布局、分发、自动已读或翻译。
internal sealed class MessageTabCache(Grid host)
{
    private const int InactiveLimit = 3;
    private readonly List<(FeedGroup Filter, MessagePane Pane)> _inactive = [];

    internal MessagePane Switch(
        FeedGroup previous,
        MessagePane current,
        FeedGroup filter,
        Func<MessagePane> create)
    {
        bool tool = EventGroup.IsTool(filter);
        MessagePane? next = tool ? null : Take(filter);
        if (current.Content.Parent == host)
        {
            current.Content.Visibility = Visibility.Collapsed;
            _inactive.Add((previous, current));
            if (_inactive.Count > InactiveLimit)
            {
                host.Children.Remove(_inactive[0].Pane.Content);
                _inactive.RemoveAt(0);
            }
        }

        if (tool)
        {
            // 工具页不参加消息分发，保留一个空列表作为时间线接收端。
            return EventGroup.IsTool(previous) ? current : create();
        }

        if (next == null)
        {
            next = create();
            host.Children.Add(next.Content);
        }
        else
        {
            next.Content.Visibility = Visibility.Visible;
        }

        return next;
    }

    internal void Clear()
    {
        foreach ((_, MessagePane pane) in _inactive)
        {
            host.Children.Remove(pane.Content);
        }

        _inactive.Clear();
    }

    private MessagePane? Take(FeedGroup filter)
    {
        for (int i = 0; i < _inactive.Count; i++)
        {
            if (_inactive[i].Filter == filter)
            {
                MessagePane match = _inactive[i].Pane;
                _inactive.RemoveAt(i);
                return match;
            }
        }

        return null;
    }
}
