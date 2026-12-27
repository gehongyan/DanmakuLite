using System.Collections.Immutable;
using DanmakuLite.Models;
using DanmakuLite.Models.Layout;
using DanmakuLite.Models.Settings;
using DanmakuLite.Themes;

namespace DanmakuLite.Views.Workspace;

// 加号菜单和分类标签使用同一份事件订阅。拆分、合并和浮动本身都不修改订阅。
internal sealed class PanelCommands(MessageWorkspace workspace, FrameworkElement owner)
{
    private static readonly LiveEventKind[] Events = Enum.GetValues<LiveEventKind>()
        .Where(LiveEventOptions.HasReadMode).ToArray();
    private bool _light;
    private ThemeColors? _colors;
    internal AppSettings Settings { get; set; } = new();
    internal event Action<AppSettings>? Changed;
    internal event Action<string>? Notice;
    internal event Action<FeedGroup>? TabRequested;

    private LiveEventKind[] Members(FeedGroup id) =>
        Events.Where(kind => (Settings.ChatLayout.Route(kind) & id) != 0).ToArray();

    internal void ApplyAppearance(bool light, ThemeColors? colors) => (_light, _colors) = (light, colors);

    // ContextMenu 在单独的弹窗里，动态创建的标签和浮窗需要在展开时同步当前配色。
    private void Prepare(ContextMenu menu)
    {
        menu.Items.Clear();
        menu.SetResourceReference(FrameworkElement.StyleProperty, "ActionMenu");
        ThemePalette.Apply(menu, _light, _colors);
    }

    private static MenuItem Command(string label, Action action, bool enabled = true, string? icon = null)
    {
        MenuItem item = new()
        { Header = label, IsEnabled = enabled, Icon = icon };
        item.Click += (_, _) => action();
        return item;
    }

    internal void Populate(ContextMenu menu)
    {
        Prepare(menu);
        foreach ((FeedGroup id, string? name) in EventGroup.BuiltIn.Where(item => (item.Group & FeedGroup.All) != 0))
        {
            AddGroup(menu, id, name);
        }

        menu.Items.Add(new Separator());
        foreach ((FeedGroup id, string? name) in EventGroup.BuiltIn.Where(item => (item.Group & FeedGroup.Tools) != 0))
        {
            bool separate = workspace.IsSeparatePanel(id);
            bool tab = !workspace.IsSplit && (workspace.AvailablePanels & id) != 0;
            bool enabled = tab || workspace.CanAddPanel(id);
            string icon = id switch
            {
                FeedGroup.Rank => "\uE9D2",
                FeedGroup.GuardMembers => "\uE716",
                _ => "\uE7F0"
            };
            MenuItem item = Command(name, () => AddTool(id), enabled, icon);
            item.Tag = id;
            item.InputGestureText = tab ? "切换标签" : separate ? "已独立" : !enabled ? "空间不足"
                : id == FeedGroup.Rank && !Settings.IsEventVisible(LiveEventKind.Rank) ? "开启高能榜统计" : "添加";
            menu.Items.Add(item);
        }
        menu.Items.Add(new Separator());
        foreach (EventGroup group in Settings.ChatLayout.Groups)
        {
            AddGroup(menu, group.Id, group.Name);
        }

        bool canCreate = EventGroup.NextId(Settings.ChatLayout.Groups) != FeedGroup.None;
        menu.Items.Add(Command(canCreate ? "新建分组…" : "分组数量已达上限", () => EditGroup(null), canCreate, "\uE710"));
    }

    internal void PopulateTool(FeedGroup id, ContextMenu menu)
    {
        Prepare(menu);
        bool existing = !workspace.IsSplit && (workspace.AvailablePanels & id) != 0;
        bool enabled = existing || workspace.CanAddPanel(id);
        string label = existing ? "切换到独立标签" : workspace.IsSplit ? "移入独立面板" : "移入独立标签";
        MenuItem item = Command(label, () => AddTool(id), enabled, workspace.IsSplit ? "\uE8A9" : "\uE8A7");
        if (!enabled)
        {
            item.InputGestureText = "空间不足";
        }

        menu.Items.Add(item);
        AddFloatCommand(menu.Items, id);
    }

    private void AddFloatCommand(ItemCollection items, FeedGroup id)
    {
        if (workspace.CanFloatPanel(id))
        {
            items.Add(Command("拆为独立窗口", () => workspace.FloatPanel(id), icon: "\uE8A7"));
        }
    }

    private void AddGroup(ContextMenu menu, FeedGroup id, string name)
    {
        LiveEventKind[] events = Members(id);
        int count = events.Count(Settings.IsEventVisible);
        bool separate = workspace.IsSeparatePanel(id);
        bool custom = (id & FeedGroup.Custom) != 0;
        bool direct = count == events.Length && !custom;
        bool tab = !workspace.IsSplit && count > 0;
        MenuItem item = direct ? Command(name, () => Separate(id), tab || count > 0 && workspace.CanAddPanel(id))
            : new MenuItem { Header = name };
        item.Tag = id;
        item.Icon = id switch
        {
            FeedGroup.Chat => "\uE8BD",
            FeedGroup.Gift => "\uE74C",
            FeedGroup.SuperChat => "\uE735",
            FeedGroup.Guard => "\uE7E3",
            FeedGroup.Entrance => "\uE77B",
            FeedGroup.Interaction => "\uE8E1",
            FeedGroup.Activity => "\uE7C1",
            FeedGroup.Room => "\uE80F",
            _ => "\uE8B7"
        };
        item.InputGestureText = events.Length == 0 ? "已移入分组" : count == 0 ? "未订阅"
            : tab && direct
                ? "切换标签"
                : separate ? "已独立" : direct && !item.IsEnabled ? "空间不足" : $"{count}/{events.Length} 项";
        if (!direct)
        {
            PopulateGroup(item.Items, id, events, false);
        }

        menu.Items.Add(item);
    }

    internal void PopulateCategory(FeedGroup id, ContextMenu menu)
    {
        Prepare(menu);
        if ((id & FeedGroup.Tools) != 0)
        {
            AddFloatCommand(menu.Items, id);
        }

        if (id is FeedGroup.Captions or FeedGroup.GuardMembers)
        {
            string name = id == FeedGroup.Captions ? "字幕" : "大航海成员";
            string action = workspace.IsSplit ? $"收起{name}面板" : $"关闭{name}标签";
            menu.Items.Add(Command(action, () => workspace.RemoveTool(id), icon: "\uE711"));
        }
        else if (id == FeedGroup.Rank)
        {
            menu.Items.Add(Command("仅在统计栏显示榜首", () => workspace.RemoveTool(id), icon: "\uE9D2"));
            menu.Items.Add(Command("关闭高能榜并停订", () =>
            {
                workspace.RemoveTool(id);
                SetEvents([LiveEventKind.Rank], false);
            }, icon: "\uE711"));
        }
        else
        {
            PopulateGroup(menu.Items, id, Members(id), true);
        }
    }

    private void PopulateGroup(ItemCollection items, FeedGroup id, LiveEventKind[] events, bool fromHandle)
    {
        EventGroup? custom = Settings.ChatLayout.Groups.FirstOrDefault(item => item.Id == id);
        int count = events.Count(Settings.IsEventVisible);
        if (!workspace.IsSplit && !fromHandle && count > 0)
        {
            items.Add(Command("切换到此标签", () => TabRequested?.Invoke(id), icon: "\uE8A7"));
        }

        if (workspace.CanAddPanel(id))
        {
            items.Add(Command(count < events.Length
                ? "按当前订阅拆出面板"
                : "拆为独立面板", () => workspace.AddPanel(id), icon: "\uE8A9"));
        }

        AddFloatCommand(items, id);
        if (count < events.Length)
        {
            bool add = !fromHandle && !workspace.IsSeparatePanel(id);
            string label = $"开启全部 {events.Length} 项" + (!add ? "" : workspace.CanManagePanels ? "并添加面板" : "并添加标签");
            items.Add(Command(label, () =>
            {
                SetEvents(events, true);
                if (add)
                {
                    Separate(id);
                }
            }, icon: "\uE73A"));
        }
        if (custom != null)
        {
            items.Add(Command("编辑分组…", () => EditGroup(custom), icon: "\uE70F"));
            items.Add(Command("删除分组，保留订阅", () => DeleteGroup(id), icon: "\uE74D"));
        }
        if (count > 0)
        {
            bool shared = events.Any(kind =>
                Settings.IsEventVisible(kind) && (Settings.ChatLayout.Route(kind) & ~id) != 0);
            string label = $"关闭分类并停订 {count} 项" + (shared ? "（含共享事件）" : "");
            items.Add(Command(label, () => SetEvents(events, false), icon: "\uE711"));
        }
        items.Add(new Separator());
        foreach (LiveEventKind kind in events)
        {
            MenuItem item = Command(LiveEventOptions.Label(kind), () =>
            {
                bool enable = !Settings.IsEventVisible(kind);
                SetEvents([kind], enable);
                if (enable && count == 0 && !fromHandle)
                {
                    Separate(id);
                }
            });
            item.IsChecked = Settings.IsEventVisible(kind);
            item.Tag = kind;
            items.Add(item);
        }
    }

    private void AddTool(FeedGroup id)
    {
        if (id == FeedGroup.Rank && !Settings.IsEventVisible(LiveEventKind.Rank))
        {
            SetEvents([LiveEventKind.Rank], true);
        }

        Separate(id);
    }

    private void Separate(FeedGroup id)
    {
        if (!workspace.CanManagePanels)
        {
            if ((id & FeedGroup.Tools) != 0 && (workspace.AvailablePanels & id) == 0)
            {
                workspace.AddPanel(id);
            }

            TabRequested?.Invoke(id);
            return;
        }
        if (workspace.IsSeparatePanel(id) || workspace.AddPanel(id))
        {
            return;
        }

        if (!workspace.IsSplit)
        {
            TabRequested?.Invoke(id);
        }
        else
        {
            Notice?.Invoke("空间不足，已保留当前布局，拉大窗口后可拆出面板");
        }
    }

    private void SetEvents(LiveEventKind[] kinds, bool enabled)
    {
        foreach (LiveEventKind kind in kinds)
        {
            Settings.SetEventVisible(kind, enabled);
        }

        Changed?.Invoke(Settings);
    }

    private void EditGroup(EventGroup? existing)
    {
        ImmutableArray<EventGroup> groups = Settings.ChatLayout.Groups;
        FeedGroup id = existing?.Id ?? EventGroup.NextId(groups);
        if (id == FeedGroup.None || Window.GetWindow(owner) is not { } window)
        {
            return;
        }

        string[] reserved = EventGroup.BuiltIn.Select(item => item.Name).Concat(groups.Select(g => g.Name)).ToArray();
        EventGroupWindow editor = new(existing?.Name ?? "", existing?.Events ?? [], reserved,
            kind => Settings.IsEventVisible(kind) ? null : "已关闭")
        {
            Owner = window,
            KeepOriginal = existing?.KeepOriginal ?? true
        };
        if (editor.ShowDialog() != true)
        {
            return;
        }

        SaveGroup(new EventGroup(id, editor.GroupName, editor.Selection, editor.KeepOriginal), editor.EnableSelected);
    }

    internal void SaveGroup(EventGroup group, bool enable)
    {
        bool create = Settings.ChatLayout.Groups.All(item => item.Id != group.Id);
        Settings.ChatLayout = Settings.ChatLayout.SaveGroup(group);
        if (enable)
        {
            SetEvents(group.Events, true);
        }
        else
        {
            Changed?.Invoke(Settings);
        }

        if (!group.Events.Any(Settings.IsEventVisible))
        {
            Notice?.Invoke("分组已保存，可从加号菜单开启事件");
        }
        else if (create)
        {
            Separate(group.Id);
        }
    }

    internal void DeleteGroup(FeedGroup id)
    {
        Settings.ChatLayout = Settings.ChatLayout.DeleteGroup(id);
        Changed?.Invoke(Settings);
    }
}
