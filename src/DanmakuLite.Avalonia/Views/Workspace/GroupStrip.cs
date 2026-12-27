using DanmakuLite.Desktop.Views.Feed;

namespace DanmakuLite.Desktop.Views.Workspace;

internal sealed class GroupStrip : UserControl
{
    private readonly List<GroupTab> _tabs = [];

    internal GroupStrip(ChatLayout layout, FeedGroup groups, bool single, Action<FeedGroup> select,
        Func<FeedGroup, IEnumerable<Control>> menu, DockGesture? drag)
    {
        List<(FeedGroup Id, string Label)> entries = [];
        StackPanel content = Ui.Inline(single ? 0 : 4);
        content.VerticalAlignment = VerticalAlignment.Center;
        void Add(FeedGroup id, string label)
        {
            GroupTab tab = new(id, label, single, select);
            content.Children.Add(tab);
            _tabs.Add(tab);
            entries.Add((id, label));
            Ui.AttachMenu(tab, () => menu(id));
            drag?.Attach(tab, id);
        }
        if (single)
        {
            Add(FeedGroup.None, "全部");
        }
        foreach ((FeedGroup id, string label) in EventGroup.BuiltIn)
        {
            if ((id & groups & FeedGroup.All) != 0)
            {
                Add(id, label);
            }
        }
        foreach (EventGroup group in layout.Groups)
        {
            if ((group.Id & groups) != 0)
            {
                Add(group.Id, group.Name);
            }
        }
        foreach ((FeedGroup id, string label) in EventGroup.BuiltIn)
        {
            if ((id & groups & FeedGroup.Tools) != 0)
            {
                Add(id, label);
            }
        }

        IEnumerable<Control> ShowAll()
        {
            foreach ((FeedGroup id, string name) in entries)
            {
                if (single)
                {
                    yield return Ui.Menu(name, () => select(id));
                }
                else
                {
                    yield return new MenuItem { Header = name, ItemsSource = menu(id).ToArray() };
                }
            }
        }
        Content = new OverflowStrip(content, "全部分类", ShowAll);
        if (single)
        {
            Height = 34;
            Margin = new Thickness(4, 0);
        }
    }

    internal void Update(FeedController feed, FeedGroup current)
    {
        foreach (GroupTab tab in _tabs)
        {
            tab.Update(current == tab.Group, feed.Unread(tab.Group));
        }
    }
}
