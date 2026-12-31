using System.Collections.Immutable;
using DanmakuLite.Controls;
using DanmakuLite.Models.Layout;
using DanmakuLite.Themes;
using DanmakuLite.ViewModels.Messages;
using DanmakuLite.Views.Workspace;

namespace DanmakuLite.Views.Messages;

internal partial class MessageTabs
{
    private readonly Dictionary<FeedGroup, MessageTab> _tabs = [];
    private ImmutableArray<EventGroup> _custom = [];

    internal event Action<FeedGroup?>? Selected;
    internal MessageTab this[FeedGroup group] => _tabs[group];

    public MessageTabs()
    {
        InitializeComponent();
    }

    internal void Attach(PanelCommands commands)
    {
        // 标签与分栏面板共用分类定义，不靠 XAML 子元素的位置匹配事件。
        foreach ((FeedGroup group, string name) in EventGroup.BuiltIn)
        {
            AddTab(group, name, commands);
        }

        commands.TabRequested += SelectTab;
        All.ContextMenu = new ContextMenu();
        All.ContextMenuOpening += (_, _) => commands.Populate(All.ContextMenu);
    }

    internal void Display(FeedGroup available, PanelCommands commands, FeedProjection feed)
    {
        ImmutableArray<EventGroup> groups = commands.Settings.ChatLayout.Groups;
        if (_custom != groups)
        {
            UpdateCustomTabs(groups, commands);
            UpdateUnread(feed);
        }

        foreach ((FeedGroup group, MessageTab tab) in _tabs)
        {
            bool visible = (available & group) != 0;
            tab.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
            if (!visible && tab.IsChecked == true)
            {
                SelectAll();
            }
        }
    }

    internal void UpdateUnread(FeedProjection feed)
    {
        foreach ((FeedGroup id, MessageTab tab) in _tabs)
        {
            tab.Unread = feed.Unread(id);
        }

        All.Unread = feed.AllTabUnread;
    }

    internal void SelectAll() => All.IsChecked = true;

    private void UpdateCustomTabs(ImmutableArray<EventGroup> groups, PanelCommands commands)
    {
        foreach (EventGroup previous in _custom)
        {
            if (groups.Any(item => item.Id == previous.Id))
            {
                continue;
            }

            MessageTab tab = _tabs[previous.Id];
            if (tab.IsChecked == true)
            {
                SelectAll();
            }

            Strip.Children.Remove(tab);
            _tabs.Remove(previous.Id);
        }

        foreach (EventGroup item in groups)
        {
            if (_tabs.TryGetValue(item.Id, out MessageTab? tab))
            {
                tab.Content = item.Name;
            }
            else
            {
                AddTab(item.Id, item.Name, commands);
            }
        }

        _custom = groups;
    }

    private void AddTab(FeedGroup group, string name, PanelCommands commands)
    {
        MessageTab tab = new()
        {
            Style = Resources.Require<Style>("Tab"),
            Content = name,
            Tag = group,
            ToolTip = "右键管理分类，滚轮横向浏览",
            ContextMenu = new ContextMenu()
        };
        tab.ContextMenuOpening += (_, _) => commands.PopulateCategory(group, tab.ContextMenu);
        _tabs.Add(group, tab);
        Strip.Children.Add(tab);
    }

    private void SelectTab(FeedGroup group)
    {
        if (!_tabs.TryGetValue(group, out MessageTab? tab) || tab.Visibility != Visibility.Visible)
        {
            return;
        }

        tab.IsChecked = true;
        tab.BringIntoView();
    }

    private void FilterChanged(object sender, RoutedEventArgs e)
    {
        if (!IsInitialized || e.OriginalSource is not MessageTab tab)
        {
            return;
        }

        Selected?.Invoke(tab.Tag is FeedGroup group ? group : null);
        tab.BringIntoView();
    }

    private void TabWheel(object sender, MouseWheelEventArgs e)
    {
        if (Scroll.ScrollableWidth <= 0)
        {
            return;
        }

        Scroll.ScrollToHorizontalOffset(Scroll.HorizontalOffset - Math.Sign(e.Delta) * 100);
        e.Handled = true;
    }
}
