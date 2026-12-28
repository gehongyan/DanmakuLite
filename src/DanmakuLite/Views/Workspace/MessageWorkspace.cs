using DanmakuLite.Models.Layout;
using DanmakuLite.Models.Settings;
using DanmakuLite.ViewModels;
using DanmakuLite.ViewModels.Messages;
using DanmakuLite.ViewModels.Rankings;
using DanmakuLite.Views.Captions;
using DanmakuLite.Views.Messages;

namespace DanmakuLite.Views.Workspace;

// 所有面板共享 ChatView 的时间线、翻译和已读状态，只有列表及滚动位置属于各栏。
internal sealed class MessageWorkspace
{
    private readonly Grid _host;
    private readonly MessageTabCache _tabs;
    private readonly ChatViewModel _model;
    private readonly Action _refresh;
    private readonly List<MessagePane> _panes = [];
    private readonly List<PaneSurface> _surfaces = [];
    private readonly List<FloatingFeedWindow> _windows = [];
    private readonly ChatTemplateSelector _templates;
    private static readonly ChatLayout DefaultLayout = new();
    private ChatLayout _settings = DefaultLayout;
    private WorkspaceLayout _layout = WorkspaceLayout.Create(new(), 1);
    private FeedGroup _available = FeedGroup.All;
    private bool _rankEnabled;
    private FeedGroup _filter;
    private FeedGroup SelectedTool => _filter & FeedGroup.Tools;
    private bool _single;
    private bool _compact;
    private bool _visible;
    private WorkspaceMode? _mode;
    private WorkspaceLayout? _projected;

    private Size _viewportSize;
    private WorkspaceViewport Viewport => new(_viewportSize.Width, _viewportSize.Height, _available);
    private bool IsFallback => _settings.Workspace != null && _mode != WorkspaceMode.Saved;
    private WorkspaceLayout Displayed =>
        _mode == WorkspaceMode.Saved && _projected is { } projected ? projected : _layout;
    private Action<FloatingFeedWindow>? _appearance;
    internal IReadOnlyList<MessagePane> Panes => _panes;
    internal PaneFeed[] Feeds { get; private set; } = [];
    internal MessageMenu Actions { get; }
    internal PanelCommands Commands { get; }
    internal CaptionPane? Captions { get; private set; }
    internal RankPane? Ranking { get; private set; }
    internal RankPane? Members { get; private set; }
    internal RankListViewModel AudienceList { get; } = new(RoomRankKind.Audience);
    internal RankListViewModel MemberList { get; } = new(RoomRankKind.GuardWeekly);
    internal event Action? PanelsChanged;
    internal event Action? ToggleCaptions;
    internal bool CanManagePanels => !_single && _settings.Columns > 1 && Viewport.CanSplit;
    internal bool IsSplit => _surfaces.Count > 0;
    internal bool IsResizingFloatingWindow => _windows.Exists(static window => window.IsResizing);
    internal FeedGroup AvailablePanels => _available;
    internal event Action<ChatLayout>? LayoutEdited;
    internal event Action<FeedGroup>? MarkReadRequested;
    internal event Action<ChatLine>? UnpinRequested;
    internal event Action<ChatLine>? ReadRequested;

    internal MessageWorkspace(Grid host, ChatViewModel model, ChatTemplateSelector templates, Action refresh)
    {
        _host = host;
        _tabs = new MessageTabCache(host);
        Actions = new MessageMenu(model);
        Commands = new PanelCommands(this, host);
        _model = model;
        _templates = templates;
        _refresh = refresh;
        Reflow(notify: false);
    }

    internal void SetViewportSize(Size size, bool preview = false)
    {
        // 预览可能在临界宽度保留了原栏数。松手时尺寸相同也要重新判断，模式不变则复用面板。
        _viewportSize = size;
        Reflow(previewFrom: preview ? _mode : null);
    }

    internal void StopScrolling()
    {
        foreach (MessagePane pane in _panes)
        {
            pane.StopScrolling();
        }
    }

    private FeedGroup VisibleTools(WorkspaceLayout? layout)
    {
        FeedGroup tools = FeedGroup.None;
        if (layout?.Contains(FeedGroup.Captions) == true)
        {
            tools |= FeedGroup.Captions;
        }

        if (_rankEnabled && layout?.Contains(FeedGroup.Rank) == true)
        {
            tools |= FeedGroup.Rank;
        }

        if (layout?.Contains(FeedGroup.GuardMembers) == true)
        {
            tools |= FeedGroup.GuardMembers;
        }

        return tools;
    }

    internal void Configure(ChatLayout layout, bool single, bool compact, FeedGroup available = FeedGroup.All,
        bool rankEnabled = false)
    {
        _rankEnabled = rankEnabled;
        available |= VisibleTools(layout.Workspace);
        bool changed = layout != _settings || available != _available;
        _settings = layout;
        _available = available;
        if (changed)
        {
            _projected = layout.Workspace is { } saved && saved.IsValid()
            ? saved.WithVisibleRoot(available) : null;
        }

        _single = single;
        _compact = compact;
        Reflow(force: changed);
        if (!IsSplit)
        {
            _panes[0].Feed.Margin = Margin();
        }
    }

    internal void SelectFilter(FeedGroup? filter, bool compact)
    {
        FeedGroup previous = _filter;
        _filter = filter ?? FeedGroup.None;
        _single = filter != null || compact;
        if (Reflow(notify: false) || IsSplit || previous == _filter)
        {
            return;
        }

        if (EventGroup.IsTool(previous))
        {
            DetachTools();
        }

        MessagePane pane = _tabs.Switch(previous, _panes[0], _filter, CreateSinglePane);
        pane.Feed.Margin = Margin();
        _panes[0] = pane;
        Feeds[0] = pane.Messages;
        if ((_available & SelectedTool) != 0)
        {
            _host.Children.Add(Tool(SelectedTool));
        }

        if (SelectedTool != FeedGroup.None || EventGroup.IsTool(previous))
        {
            PanelsChanged?.Invoke();
        }
    }

    internal void ClearMessages()
    {
        _tabs.Clear();
        foreach (MessagePane pane in _panes)
        {
            pane.Clear();
        }
    }

    internal void UpdateUnread(FeedGroup manual)
    {
        foreach (PaneSurface surface in _surfaces)
        {
            surface.UpdateUnread((surface.Groups & manual) != 0);
        }
    }

    internal void ApplyAppearance(
        bool light,
        Brush background,
        double foregroundOpacity,
        bool highContrast,
        ThemeColors? colors = null)
    {
        Commands.ApplyAppearance(light, colors);
        Themes.ThemePalette.Apply(Actions, light, colors);
        _appearance = window => window.ApplyAppearance(light, background, foregroundOpacity, highContrast, colors);
        foreach (FloatingFeedWindow window in _windows)
        {
            _appearance(window);
        }
    }

    internal void SetVisible(bool visible)
    {
        _visible = visible;
        if (!visible)
        {
            Actions.Dismiss();
        }

        foreach (FloatingFeedWindow window in _windows)
        {
            if (visible && !window.IsVisible)
            {
                window.Show();
            }
            else if (!visible && window.IsVisible)
            {
                window.Hide();
            }
        }
    }

    internal MessagePane For(FeedGroup group)
    {
        foreach (MessagePane pane in _panes)
        {
            if ((pane.Groups & group) != 0)
            {
                return pane;
            }
        }

        throw new InvalidOperationException("消息分类没有对应的面板。");
    }

    internal bool IsSeparatePanel(FeedGroup group) =>
        System.Numerics.BitOperations.IsPow2((uint)group) && _surfaces.Any(surface => surface.Groups == group);

    internal bool CanAddPanel(FeedGroup group) => SplitPanel(group) != null;

    internal bool CanFloatPanel(FeedGroup group) => FloatingLayout(group) != null;

    internal bool FloatPanel(FeedGroup group)
    {
        if (FloatingLayout(group) is not { } next)
        {
            return false;
        }

        Edit(next);
        return _surfaces.Any(surface => surface.Floating && surface.Groups == group);
    }

    private WorkspaceLayout? FloatingLayout(FeedGroup group)
    {
        if (!IsSplit || !System.Numerics.BitOperations.IsPow2((uint)group)
            || IsFallback || Window.GetWindow(_host) is not { } owner)
        {
            return null;
        }

        WorkspaceLayout layout = Displayed;
        if (EventGroup.IsTool(group))
        {
            if (group == FeedGroup.Rank && !_rankEnabled)
            {
                return null;
            }
            // 字幕条和榜首可直接浮动，不要求主窗口先放得下额外的一栏。
            layout = layout.AddTool(group, below: false);
        }
        else if ((_available & group) == 0)
        {
            return null;
        }

        if (_surfaces.Any(surface => surface.Floating && surface.Groups == group))
        {
            return null;
        }

        double left = double.IsFinite(owner.Left) ? owner.Left : 0;
        double top = double.IsFinite(owner.Top) ? owner.Top : 0;
        double offset = 24 * (_windows.Count % 6 + 1);
        WorkspaceLayout next = layout.Float(group, left + Math.Max(0, owner.ActualWidth - 64) + offset, top + offset);
        return next != layout && Viewport.Fits(next) ? next : null;
    }

    internal bool AddPanel(FeedGroup group)
    {
        if (SplitPanel(group) is not { } next)
        {
            return false;
        }

        if (group == FeedGroup.Rank && !_rankEnabled)
        {
            return false;
        }

        Save(next);
        Reflow(force: true);
        return IsSeparatePanel(group) || !IsSplit && (_available & group) != 0;
    }

    internal void RemoveTool(FeedGroup group)
    {
        if (_settings.Workspace?.RemoveTool(group) is not { } next || next == _settings.Workspace)
        {
            return;
        }

        Save(next);
        Reflow(force: true);
    }

    private WorkspaceLayout? SplitPanel(FeedGroup group)
    {
        if (EventGroup.IsTool(group))
        {
            if (IsSeparatePanel(group) || (_available & group) != 0)
            {
                return null;
            }

            WorkspaceLayout current = _settings.Workspace
                ?? WorkspaceLayout.Create(_settings, _mode == WorkspaceMode.ThreeColumns ? 3 : 2);
            foreach (bool below in new[] { false, true })
            {
                WorkspaceLayout withTool = current.AddTool(group, below);
                if (!CanManagePanels || Viewport.Fits(withTool, group))
                {
                    return withTool;
                }
            }
            return null;
        }
        // 已保存的布局暂时放不下时，不能用自动回退的分栏覆盖它。
        if (!IsSplit || !System.Numerics.BitOperations.IsPow2((uint)group)
            || IsFallback)
        {
            return null;
        }

        PaneSurface? source = _surfaces.FirstOrDefault(surface => (surface.Groups & group) != 0);
        if (source == null || source.Groups == group)
        {
            return null;
        }

        // 浮窗不支持嵌套，拆出的分类停靠到主窗。使用完整布局保留未订阅分类的位置。
        FeedGroup target = source.Floating ? _surfaces.First(s => !s.Floating).Groups : source.Groups;
        WorkspaceLayout layout = Displayed;
        WorkspaceLayout next = layout.Dock(group, target, DockPosition.Right);
        if (next != layout && Viewport.Fits(next))
        {
            return next;
        }

        next = layout.Dock(group, target, DockPosition.Bottom);
        return next != layout && Viewport.Fits(next) ? next : null;
    }

    private Thickness Margin() => _compact ? new Thickness(8, 2, 5, 1) : new Thickness(12, 4, 8, 0);

    private bool Reflow(bool force = false, bool notify = true, WorkspaceMode? previewFrom = null)
    {
        Window? owner = Window.GetWindow(_host);
        WorkspaceViewport viewport = Viewport with { PreviewFrom = previewFrom };
        WorkspaceMode mode = viewport.Select(_settings.Columns, _projected, _single, owner != null);
        if (!force && mode == _mode)
        {
            return false;
        }

        _mode = mode;
        _layout = mode switch
        {
            WorkspaceMode.Saved => _settings.Workspace ?? throw new InvalidOperationException("未载入已保存的布局。"),
            WorkspaceMode.ThreeColumns => WorkspaceLayout.Create(_settings, 3),
            WorkspaceMode.TwoColumns => WorkspaceLayout.Create(_settings, 2),
            _ => WorkspaceLayout.Create(_settings, 1)
        };
        DetachTools();
        CloseWindows();
        _surfaces.Clear();
        _panes.Clear();
        _tabs.Clear();
        _host.Children.Clear();
        if (mode == WorkspaceMode.Single)
        {
            MessagePane feed = NewPane(_available & FeedGroup.Messages);
            if ((_available & SelectedTool) != 0)
            {
                _host.Children.Add(Tool(SelectedTool));
            }
            else
            {
                _host.Children.Add(feed.Content);
            }
        }
        else
        {
            _host.Children.Add(Build(() => Displayed.Root));
            if (owner != null)
            {
                foreach (FloatingPane pane in Displayed.Floating)
                {
                    if ((pane.Groups & _available) != 0)
                    {
                        OpenWindow(owner, pane);
                    }
                }
            }
            // 只打开工具面板时，消息时间线仍需保留一个空的接收端。
            if (_panes.Count == 0)
            {
                NewPane(FeedGroup.None);
            }
        }
        Feeds = _panes.Select(pane => pane.Messages).ToArray();
        PanelsChanged?.Invoke();
        if (notify)
        {
            _refresh();
        }

        return true;
    }

    private MessagePane CreateSinglePane() => CreatePane(_available & FeedGroup.Messages);

    private void DetachTools()
    {
        Captions?.Reset();
        Ranking?.Detach();
        Members?.Detach();
        if (!IsSplit && (Captions as FrameworkElement ?? Ranking ?? Members) is { } tool)
        {
            _host.Children.Remove(tool);
        }

        Captions = null;
        Ranking = null;
        Members = null;
    }

    private MessagePane NewPane(FeedGroup groups)
    {
        MessagePane pane = CreatePane(groups);
        _panes.Add(pane);
        return pane;
    }

    private MessagePane CreatePane(FeedGroup groups)
    {
        MessagePane pane = new(groups, _model, _templates, _refresh);
        Actions.Attach(pane.Content);
        pane.UnpinRequested += line => UnpinRequested?.Invoke(line);
        pane.ReadRequested += line => ReadRequested?.Invoke(line);
        pane.Feed.Margin = Margin();
        return pane;
    }

    internal void CloseWindows()
    {
        foreach (FloatingFeedWindow window in _windows)
        {
            window.Dismiss();
        }

        _windows.Clear();
    }

    private FrameworkElement Build(Func<PaneNode> current)
    {
        PaneNode node = current();
        if (node.Groups != FeedGroup.None)
        {
            return Surface(node.Groups & _available, false);
        }

        PaneNode First() => current().Branches().First;
        PaneNode Second() => current().Branches().Second;
        (PaneNode? first, PaneNode? second) = node.Branches();
        if (!first.HasAny(_available))
        {
            return Build(Second);
        }

        if (!second.HasAny(_available))
        {
            return Build(First);
        }

        // 路径随分隔条的比例更新。保留现有列表、滚动位置及隐藏分类在树中的位置。
        return new PaneSplit(node, _available, Build(First), Build(Second), ratio =>
        {
            WorkspaceLayout resized = Displayed.Resize(current(), ratio);
            if (IsFallback)
            {
                _layout = resized;
            }
            else if (resized != Displayed)
            {
                Save(resized);
            }
        });
    }

    private FrameworkElement Tool(FeedGroup group)
    {
        if (group == FeedGroup.Captions)
        {
            Captions = new CaptionPane();
            Captions.ToggleRequested += () => ToggleCaptions?.Invoke();
            return Captions;
        }
        RankPane list = new(group == FeedGroup.Rank ? AudienceList : MemberList);
        if (group == FeedGroup.Rank)
        {
            Ranking = list;
        }
        else
        {
            Members = list;
        }

        list.SetBinding(Control.FontSizeProperty, new System.Windows.Data.Binding(nameof(ChatViewModel.TextSize))
        {
            Source = _model
        });
        return list;
    }

    private PaneSurface Surface(FeedGroup groups, bool floating)
    {
        PaneSurface surface = (groups & FeedGroup.Tools) != 0
            ? new PaneSurface(groups, Tool(groups), floating)
            : new PaneSurface(NewPane(groups), floating, _settings.Groups);
        surface.MenuRequested += Commands.PopulateCategory;
        surface.MarkPaneRead.Click += (_, _) => MarkReadRequested?.Invoke(groups);
        surface.Drag += Drag;
        surface.CancelDrag += ClearHints;
        _surfaces.Add(surface);
        return surface;
    }

    private void OpenWindow(Window owner, FloatingPane pane)
    {
        PaneSurface surface = Surface(pane.Groups & _available, true);
        FloatingFeedWindow window = new(owner, pane, surface, surface.Title);
        window.ResizeStarted += StopScrolling;
        _appearance?.Invoke(window);
        window.DockRequested += () =>
        {
            if (!_windows.Contains(window))
            {
                return;
            }

            PaneSurface? target = _surfaces.FirstOrDefault(s => !s.Floating && (s.Groups & pane.ReturnTo) != 0);
            target ??= _surfaces.FirstOrDefault(s => !s.Floating && (s.Groups & FeedGroup.Messages) != 0);
            target ??= _surfaces.First(s => !s.Floating);
            WorkspaceLayout layout = Displayed;
            if (((surface.Groups | target.Groups) & FeedGroup.Tools) == 0)
            {
                Edit(layout.Dock(surface.Groups, target.Groups, DockPosition.Center));
            }
            else
            {
                WorkspaceLayout docked = layout.Dock(surface.Groups, target.Groups, DockPosition.Right);
                if (!Viewport.Fits(docked))
                {
                    docked = layout.Dock(surface.Groups, target.Groups, DockPosition.Bottom);
                }
                // 分栏过窄时收回工具浮窗仍能还原为字幕条或统计栏，保留原有订阅。
                if (!Viewport.Fits(docked) && (surface.Groups & FeedGroup.Tools) != 0)
                {
                    RemoveTool(surface.Groups);
                }
                else
                {
                    Edit(docked);
                }
            }
        };
        window.BoundsChanged += bounds =>
        {
            if (!_windows.Contains(window) || !_visible)
            {
                return;
            }

            FloatingPane[] updated = _layout.Floating.Select(p => p.Groups == bounds.Groups ? bounds : p).ToArray();
            Save(_layout with { Floating = updated });
        };
        _windows.Add(window);
        if (_visible)
        {
            window.Show();
        }
    }

    private void Save(WorkspaceLayout layout)
    {
        if (!layout.IsValid())
        {
            return;
        }

        _layout = layout;
        _available = (_available & FeedGroup.Messages) | VisibleTools(layout);
        _mode = WorkspaceMode.Saved;
        _projected = layout.WithVisibleRoot(_available);
        _settings = _settings with { Workspace = layout };
        LayoutEdited?.Invoke(_settings);
    }

    internal void Edit(WorkspaceLayout next)
    {
        if (IsFallback || next == _layout || !next.IsValid() || !Viewport.Fits(next))
        {
            return;
        }

        Save(next);
        Reflow(force: true);
    }

    private void ClearHints()
    {
        foreach (PaneSurface surface in _surfaces)
        {
            surface.Preview(null, null);
        }
    }

    private void Drag(FeedGroup source, bool dropped)
    {
        ClearHints();
        if (IsFallback)
        {
            if (!dropped)
            {
                _surfaces.First(s => s.Groups.HasFlag(source)).Preview(null, "拉大窗口恢复原布局后可拖放");
            }

            return;
        }
        WorkspaceLayout layout = Displayed;
        // 使用捕获鼠标的 Thumb，在不同窗口间移动也无需导出剪贴板或接受外部拖放。
        foreach (PaneSurface surface in _surfaces.OrderByDescending(s => s.Floating))
        {
            Point point = Mouse.GetPosition(surface);
            if (!new Rect(surface.RenderSize).Contains(point))
            {
                continue;
            }

            DockPosition position = surface.Position(point);
            if (position == DockPosition.Center
                && !surface.Floating
                && ((source | surface.Groups) & FeedGroup.Tools) != 0)
            {
                position = DockPosition.Right;
            }

            if (source == surface.Groups)
            {
                return;
            }

            WorkspaceLayout next = layout.Dock(source, surface.Groups, position);
            if (next == layout || !next.Root.HasAny(_available))
            {
                return;
            }

            if (dropped)
            {
                Edit(next);
            }
            else
            {
                surface.Preview(position, !Viewport.Fits(next) ? "空间不足，请拉大窗口"
                : position == DockPosition.Center ? "合并到此处" : "拆分到此处");
            }

            return;
        }
        Window? owner = Window.GetWindow(_host);
        if (owner == null || new Rect(owner.RenderSize).Contains(Mouse.GetPosition(owner)))
        {
            return;
        }

        Point cursor = Mouse.GetPosition(owner);
        WorkspaceLayout floating = layout.Float(source, owner.Left + cursor.X - 45, owner.Top + cursor.Y - 14);
        if (floating == layout || !floating.Root.HasAny(_available))
        {
            return;
        }

        if (dropped)
        {
            Edit(floating);
        }
        else
        {
            _surfaces.First(s => s.Groups.HasFlag(source)).Preview(null, "松开以浮动");
        }
    }
}
