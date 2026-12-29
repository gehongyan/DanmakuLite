using Avalonia.Interactivity;
using DanmakuLite.Desktop.Views.Feed;

namespace DanmakuLite.Desktop.Views.Workspace;

internal sealed class GroupStrip : UserControl
{
    private readonly List<GroupTab> _tabs = [];
    private readonly WrapPanel? _handles;

    internal GroupStrip(ChatLayout layout, FeedGroup groups, bool single, Action<FeedGroup> select,
        Func<FeedGroup, IEnumerable<Control>> menu, DockGesture? drag)
    {
        Panel content;
        if (single)
        {
            content = Ui.Inline(0);
            content.Height = 34;
            ScrollViewer scroll = Ui.Scroll(content, horizontal: true);
            scroll.Focusable = false;
            scroll.AddHandler(PointerWheelChangedEvent, Scroll, RoutingStrategies.Tunnel);
            Border rule = new()
            {
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(6, 0),
                Child = scroll
            };
            rule.Bind(Border.BorderBrushProperty, rule.GetResourceObservable("Line"));
            Content = rule;
            Add(FeedGroup.None, "全部");
        }
        else
        {
            _handles = new WrapPanel { Margin = new Thickness(10, 2, 5, 0) };
            Content = content = _handles;
            if (drag != null && !System.Numerics.BitOperations.IsPow2((uint)groups))
            {
                GroupTab grip = new(groups, "⠿", false, _ => { });
                content.Children.Add(grip);
                drag.Attach(grip, groups);
            }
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

        void Add(FeedGroup id, string label)
        {
            GroupTab tab = new(id, label, single, select);
            content.Children.Add(tab);
            _tabs.Add(tab);
            Ui.AttachMenu(tab, () => menu(id));
            drag?.Attach(tab, id);
        }
    }

    private static void Scroll(object? sender, PointerWheelEventArgs e)
    {
        if (sender is ScrollViewer viewer && viewer.Extent.Width > viewer.Viewport.Width && e.Delta.Y != 0)
        {
            double offset = viewer.Offset.X - Math.Sign(e.Delta.Y) * 100;
            viewer.Offset = new Vector(Math.Clamp(offset, 0, viewer.Extent.Width - viewer.Viewport.Width), 0);
            e.Handled = true;
        }
    }

    internal void AddActions(Control actions) => _handles?.Children.Add(actions);

    internal void Update(FeedController feed, FeedGroup current)
    {
        foreach (GroupTab tab in _tabs)
        {
            tab.Update(current == tab.Group, feed.Unread(tab.Group));
        }
    }
}
