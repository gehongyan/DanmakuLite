using DanmakuLite.Desktop.Views.Feed;

namespace DanmakuLite.Desktop.Views.Workspace;

internal sealed class WorkspaceMenus(
    ChatWorkspace workspace,
    Window owner,
    AppSettings settings,
    FeedController feed,
    Action<string> toast)
{
    private static readonly LiveEventKind[] Kinds =
        Enum.GetValues<LiveEventKind>().Where(LiveEventOptions.HasReadMode).ToArray();

    private IEnumerable<(FeedGroup Group, string Name)> All() =>
        EventGroup.BuiltIn.Concat(settings.ChatLayout.Groups.Select(item => (item.Id, item.Name)));

    internal string Label(FeedGroup groups) => groups == FeedGroup.None ? "全部" :
        string.Join("、", All().Where(item => (groups & item.Group) != 0).Select(item => item.Name));

    private LiveEventKind[] Members(FeedGroup group) =>
        Kinds.Where(kind => (settings.ChatLayout.Route(kind) & group) != 0).ToArray();

    internal void Show(Control stripAnchor, FeedGroup group) => Ui.OpenMenu(stripAnchor, For(group));
    internal void Add(Control anchor) => Ui.OpenMenu(anchor, AddItems(), below: true);

    private IEnumerable<Control> AddItems()
    {
        yield return Ui.Menu("新建事件分组", () => Edit(null), "\uE710",
            EventGroup.NextId(settings.ChatLayout.Groups) != FeedGroup.None);
        yield return new Separator();
        foreach ((FeedGroup group, string name) in All())
        {
            bool active = (workspace.Available & group) != 0;
            bool tool = EventGroup.IsTool(group);
            string suffix = !active ? tool ? "添加" : "启用" :
                workspace.Split && !workspace.SeparateShown(group) ? "拆分" : "已添加";
            if (!tool && Members(group).Length == 0)
            {
                continue;
            }
            MenuItem item = new()
            {
                Header = $"{name}   ·   {suffix}",
                ItemsSource = For(group).ToArray()
            };
            if (active)
            {
                item.Icon = Ui.Glyph("\uE73E", 13);
            }
            yield return item;
        }
    }

    internal IEnumerable<Control> For(FeedGroup group)
    {
        bool active = (workspace.Available & group) != 0;
        bool tool = EventGroup.IsTool(group);
        FeedGroup scope = group == FeedGroup.None ? FeedGroup.Messages : group;
        if ((feed.Subscriptions.Manual & scope) != 0 && feed.Unread(group) > 0)
        {
            yield return Ui.Menu("一键已读", () => feed.MarkRead(scope), "\uE73E");
        }
        if (group == FeedGroup.None)
        {
            yield return Ui.Menu("新建事件分组", () => Edit(null), "\uE710");
            yield break;
        }

        if (!workspace.Split && active)
        {
            yield return Ui.Menu($"切换到{Label(group)}", () => workspace.Select(group), "\uE8AB");
        }

        if (tool && !active)
        {
            bool enable = group == FeedGroup.Rank && !settings.IsEventVisible(LiveEventKind.Rank);
            string title = enable ? "启用高能榜并添加" : workspace.Split ? "拆为独立面板" : "移入独立标签";
            yield return Ui.Menu(title, () => OpenTool(group, false), "\uE710");
        }
        if (workspace.CanEdit && active && !workspace.SeparateShown(group) && !tool)
        {
            yield return Ui.Menu("拆为独立面板", () => workspace.Separate(group), "\uE8A9");
        }
        if (workspace.CanEdit && workspace.Current is { } layout)
        {
            if (workspace.Floating(group))
            {
                yield return Ui.Menu("收回主窗口", () => workspace.DockBack(group), "\uE8A7");
            }
            else if (active || tool)
            {
                yield return Ui.Menu("拆为独立窗口", () =>
                {
                    if (tool)
                    {
                        OpenTool(group, true);
                    }
                    else
                    {
                        workspace.OpenFloating(layout, group);
                    }
                }, "\uE8A7");
            }
        }
        if (tool)
        {
            if (active && settings.ChatLayout.Workspace is { } current)
            {
                yield return Ui.Menu("移出工作台", () => workspace.Save(current.RemoveTool(group), true), "\uE711");
            }
            if (group == FeedGroup.Rank && settings.IsEventVisible(LiveEventKind.Rank))
            {
                yield return Ui.Menu("关闭高能榜统计", () => Subscribe([LiveEventKind.Rank], false));
            }
            yield break;
        }

        EventGroup? custom = settings.ChatLayout.Groups.FirstOrDefault(item => item.Id == group);
        if (custom != null)
        {
            yield return Ui.Menu("编辑分组", () => Edit(custom), "\uE70F");
            yield return Ui.Menu("删除分组，保留订阅", () =>
            {
                settings.ChatLayout = settings.ChatLayout.DeleteGroup(group);
                workspace.Edited();
            }, "\uE74D");
        }
        LiveEventKind[] events = Members(group);
        int enabled = events.Count(settings.IsEventVisible);
        if (enabled < events.Length)
        {
            yield return Ui.Menu($"启用分类内全部 {events.Length} 项", () =>
            {
                Subscribe(events, true);
                workspace.Separate(group);
            }, "\uE710");
        }
        if (enabled > 0)
        {
            bool shared = events.Any(kind => settings.IsEventVisible(kind)
                && (settings.ChatLayout.Route(kind) & ~group) != 0);
            string label = $"关闭分类并停订 {enabled} 项" + (shared ? "（含共享事件）" : "");
            yield return Ui.Menu(label, () => Subscribe(events, false), "\uE711");
        }
        yield return new Separator();
        foreach (LiveEventKind kind in events)
        {
            bool visible = settings.IsEventVisible(kind);
            yield return Ui.Menu(LiveEventOptions.Label(kind), () => Subscribe([kind], !visible),
                visible ? "\uE73E" : null);
        }
    }

    private void OpenTool(FeedGroup group, bool floating)
    {
        if (group == FeedGroup.Rank && !settings.IsEventVisible(LiveEventKind.Rank))
        {
            Subscribe([LiveEventKind.Rank], true);
        }
        workspace.AddTool(group, floating);
    }

    private void Subscribe(LiveEventKind[] events, bool enable)
    {
        foreach (LiveEventKind kind in events)
        {
            settings.SetEventVisible(kind, enable);
        }
        workspace.Edited();
    }

    private async void Edit(EventGroup? existing)
    {
        FeedGroup id = existing?.Id ?? EventGroup.NextId(settings.ChatLayout.Groups);
        if (id == FeedGroup.None)
        {
            toast("自定义分组数量已达上限");
            return;
        }

        GroupEditor editor = new(settings, id, existing);
        if (await editor.ShowAsync(owner))
        {
            workspace.Edited();
            if ((workspace.Available & id) == 0)
            {
                toast("分组已保存，可从加号菜单开启事件");
            }
            else if (existing == null)
            {
                workspace.Separate(id);
            }
        }
    }
}
