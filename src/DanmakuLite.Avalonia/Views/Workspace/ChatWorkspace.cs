using DanmakuLite.Desktop.Views.Feed;
using DanmakuLite.Desktop.Views.Tools;

namespace DanmakuLite.Desktop.Views.Workspace;

internal sealed class ChatWorkspace : UserControl
{
    private readonly Window _owner;
    private readonly AppSettings _settings;
    private readonly FeedController _feed;
    private readonly RoomTools _tools;
    private readonly Action<string> _toast;
    private readonly DockGesture _gesture;
    private readonly Panel _content = new();
    private readonly List<PanelWindow> _windows = [];
    private readonly List<MessagePane> _panes = [];
    private readonly List<(FeedGroup Groups, bool Floating)> _surfaces = [];
    private readonly WorkspaceMenus _menus;
    private WorkspaceMode? _mode;
    private WorkspaceLayout? _saved;
    private WorkspaceLayout? _current;
    private ChatLayout? _config;
    private GroupStrip? _tabs;
    private MessagePane? _single;
    private FeedGroup _available;
    private FeedGroup _choice;
    private FeedGroup _manual;
    private bool _compact;
    private bool _visible;
    private bool _pending;

    internal event Action? SettingsEdited;
    internal event Action? LayoutSaved;
    internal event Action? Rebuilt;

    internal ChatWorkspace(Window owner, AppSettings settings, FeedController feed,
        RoomTools tools, Action<string> toast)
    {
        _owner = owner;
        _settings = settings;
        _feed = feed;
        _tools = tools;
        _toast = toast;
        _menus = new WorkspaceMenus(this, owner, settings, feed, toast);
        _gesture = new DockGesture(owner, PreviewDrop, Drop);
        Content = _content;
        _feed.Updated += () => _tabs?.Update(feed, _choice);
        SizeChanged += (_, _) => QueueLayout();
    }

    internal Border TabHost { get; } = new();
    internal bool Split => _mode is not (null or WorkspaceMode.Single);
    internal FeedGroup Choice => Split ? FeedGroup.None : _choice;
    internal FeedGroup Tools => (Split ? _available : _choice) & FeedGroup.Tools;
    internal FeedGroup Available => _available;
    internal bool CanEdit => Split && (_saved == null || _mode == WorkspaceMode.Saved);
    internal IReadOnlyList<PanelWindow> Windows => _windows;
    internal WorkspaceLayout? Current => _current;
    internal WorkspaceViewport Viewport => new(Bounds.Width, Bounds.Height, _available);

    internal void Configure(bool compact)
    {
        ChatLayout config = _settings.ChatLayout;
        WorkspaceLayout? saved = config.Workspace;
        FeedGroup groups = _feed.Subscriptions.Panels;
        foreach (FeedGroup tool in new[] { FeedGroup.Rank, FeedGroup.Captions, FeedGroup.GuardMembers })
        {
            if (saved?.Contains(tool) == true && (tool != FeedGroup.Rank || _feed.Subscriptions.HasRank))
            {
                groups |= tool;
            }
        }

        bool changed = _config != config || groups != _available || _compact != compact
            || _manual != _feed.Subscriptions.Manual;
        _config = config;
        _available = groups;
        _manual = _feed.Subscriptions.Manual;
        _compact = compact;
        if ((_choice & groups) == 0)
        {
            _choice = FeedGroup.None;
        }
        if (changed || _mode == null)
        {
            _saved = saved?.WithVisibleRoot(groups);
            Reflow(true);
        }
        else
        {
            foreach (PanelWindow window in _windows)
            {
                window.Apply(_settings);
            }
            _feed.Invalidate();
            UpdateTools();
        }
    }

    internal void Show(bool visible)
    {
        _visible = visible;
        _feed.SetDisplaying(visible);
        if (_visible)
        {
            Reflow(false);
        }

        foreach (PanelWindow window in _windows)
        {
            if (_visible && !window.IsVisible && _owner.IsVisible)
            {
                window.Show(_owner);
            }
            else if (!_visible)
            {
                window.Hide();
            }
        }
        UpdateTools();
    }

    private void UpdateTools() => _tools.Show(_visible ? Tools : FeedGroup.None);

    internal void Select(FeedGroup group)
    {
        if (Split || group != FeedGroup.None && (_available & group) == 0)
        {
            return;
        }

        if (_choice != group)
        {
            _choice = group;
            ShowSingle();
            Rebuilt?.Invoke();
        }
    }

    private void QueueLayout()
    {
        // 合并连续的尺寸通知。仅当工作台的结构跨过阈值时更新控件树。
        if (_pending || !_visible || _config == null
            || _mode == Viewport.Select(_config.Columns, _saved, _compact, _owner.IsVisible))
        {
            return;
        }

        _pending = true;
        Dispatcher.UIThread.Post(() =>
        {
            _pending = false;
            if (_visible)
            {
                Reflow(false);
            }
        }, DispatcherPriority.Loaded);
    }

    private void Reflow(bool force)
    {
        if (_config == null)
        {
            return;
        }
        WorkspaceMode mode = Viewport.Select(_config.Columns, _saved, _compact, _owner.IsVisible);
        if (!force && mode == _mode)
        {
            return;
        }

        Clear();
        _mode = mode;
        if (!Split)
        {
            _tabs = new GroupStrip(_config, _available, true, Select, _menus.For, null)
            {
                IsVisible = !_compact && _available != FeedGroup.None
            };
            TabHost.Child = _tabs;
            _single = CreateMessages(_available & FeedGroup.Messages, null);
            ShowSingle();
        }
        else
        {
            _current = mode == WorkspaceMode.Saved ? _saved! :
                WorkspaceLayout.Create(_config, mode == WorkspaceMode.ThreeColumns ? 3 : 2);
            _content.Children.Add(Build(() => _current!.Root));
            if (mode == WorkspaceMode.Saved)
            {
                foreach (FloatingPane pane in _current!.Floating)
                {
                    if ((pane.Groups & _available) != 0)
                    {
                        FloatWindow(pane);
                    }
                }
            }
            _feed.Show([.. _panes], true, null);
            UpdateTools();
        }
        Rebuilt?.Invoke();
    }

    private void ShowSingle()
    {
        if (_tabs == null || _single == null)
        {
            return;
        }
        bool isTool = EventGroup.IsTool(_choice);
        Control content = isTool ? _tools.Create(_choice) : _single;
        if (_content.Children.Count == 0)
        {
            _content.Children.Add(content);
        }
        else if (!ReferenceEquals(_content.Children[0], content))
        {
            _content.Children[0] = content;
        }

        if (!isTool)
        {
            _single.SetPaused(false, notify: false);
        }
        _feed.Show(isTool ? [] : [_single], false, _choice == FeedGroup.None ? null : _choice);
        _tabs.Update(_feed, _choice);
        UpdateTools();
    }

    private Control Build(Func<PaneNode> node)
    {
        PaneNode branch = node();
        if (branch.Groups != FeedGroup.None)
        {
            return Surface(branch.Groups & _available, false);
        }

        (PaneNode a, PaneNode b) = branch.Branches();
        PaneNode First() => node().Branches().First;
        PaneNode Second() => node().Branches().Second;
        if (!a.HasAny(_available))
        {
            return Build(Second);
        }
        if (!b.HasAny(_available))
        {
            return Build(First);
        }
        return new PaneSplit(branch, Build(First), Build(Second), _available, ratio =>
        {
            if (CanEdit && _current != null)
            {
                Save(_current.Resize(node(), ratio), false);
            }
        });
    }

    private Control Surface(FeedGroup groups, bool floating)
    {
        _surfaces.Add((groups, floating));
        GroupStrip strip = new(_settings.ChatLayout, groups, false,
            group => _menus.Show(stripAnchor: _owner, group), _menus.For, CanEdit ? _gesture : null);
        Control body;
        if (EventGroup.IsTool(groups))
        {
            body = Ui.Rows("Auto,*", strip, _tools.Create(groups));
        }
        else
        {
            body = CreateMessages(groups, strip);
        }
        return _gesture.Surface(groups, body, floating);
    }

    private MessagePane CreateMessages(FeedGroup groups, GroupStrip? heading)
    {
        MessagePane pane = new(groups, heading, (_manual & groups) != 0, _compact, _feed.Rows,
            _feed.Invalidate, _feed.MarkRead);
        _panes.Add(pane);
        return pane;
    }

    private void FloatWindow(FloatingPane pane)
    {
        FeedGroup groups = pane.Groups & _available;
        Control content = Surface(groups, true);
        PanelWindow window = new(_owner, pane, content, _menus.Label(groups));
        _windows.Add(window);
        window.Apply(_settings);
        window.Moved += next =>
        {
            if (_visible && _current != null && _windows.Contains(window))
            {
                FloatingPane[] panes = _current.Floating.Select(p => p.Groups == next.Groups ? next : p).ToArray();
                Save(_current with { Floating = panes }, false);
            }
        };
        window.DockRequested += () => DockBack(groups, pane.ReturnTo);
        if (_visible && _owner.IsVisible)
        {
            window.Show(_owner);
        }
    }

    internal void OpenAdd(Control button) => _menus.Add(button);
    internal IEnumerable<Control> Menu(FeedGroup group) => _menus.For(group);
    internal void Edited() => SettingsEdited?.Invoke();

    internal void AddTool(FeedGroup group, bool floating = false)
    {
        WorkspaceLayout layout = _settings.ChatLayout.Workspace
            ?? WorkspaceLayout.Create(_settings.ChatLayout, _settings.ChatLayout.Columns);
        WorkspaceLayout next = layout.AddTool(group, false);
        if (floating && CanEdit)
        {
            OpenFloating(next, group);
            return;
        }
        if (Split && !Viewport.Fits(next, group))
        {
            next = layout.AddTool(group, true);
            if (!Viewport.Fits(next, group))
            {
                _toast("请拉大窗口后再添加面板");
                return;
            }
        }
        Save(next, true);
        Select(group);
    }

    internal void Separate(FeedGroup group)
    {
        if (!Split)
        {
            Select(group);
            return;
        }

        if (_current == null || !CanEdit)
        {
            _toast("请拉大窗口以恢复保存的布局");
            return;
        }
        (FeedGroup source, bool floating) = _surfaces.FirstOrDefault(item => (item.Groups & group) != 0);
        if (source == group || source == FeedGroup.None)
        {
            return;
        }
        FeedGroup target = floating ? _surfaces.First(item => !item.Floating).Groups : source;
        WorkspaceLayout next = _current.Dock(group, target, DockPosition.Right);
        if (!Viewport.Fits(next))
        {
            next = _current.Dock(group, target, DockPosition.Bottom);
        }
        SaveIfFits(next);
    }

    internal bool SeparateShown(FeedGroup group) => _surfaces.Exists(item => item.Groups == group);

    internal bool Floating(FeedGroup group) =>
        _surfaces.Exists(item => item.Floating && (item.Groups & group) != 0);

    internal void OpenFloating(WorkspaceLayout layout, FeedGroup group)
    {
        PixelPoint point = _owner.PointToScreen(new Point(Math.Max(0, _owner.Bounds.Width - 70), 32));
        DropToWindow(layout, group, point);
    }

    private void DropToWindow(WorkspaceLayout layout, FeedGroup group, PixelPoint point)
    {
        Point start = point.ToPoint(_owner.RenderScaling);
        WorkspaceLayout next = layout.Float(group, start.X, start.Y);
        if (next == layout)
        {
            _toast("主窗口需要保留至少一个消息面板");
            return;
        }
        SaveIfFits(next);
    }

    private string? PreviewDrop(FeedGroup source, FeedGroup target, DockPosition position)
    {
        if (!CanEdit || _current == null || source == target)
        {
            return null;
        }

        WorkspaceLayout next = _current.Dock(source, target, position);
        if (next == _current || !next.Root.HasAny(_available))
        {
            return null;
        }
        return !Viewport.Fits(next) ? "空间不足，请拉大窗口"
            : position == DockPosition.Center ? "合并到此处" : "拆分到此处";
    }

    private void Drop(FeedGroup source, FeedGroup target, DockPosition position, PixelPoint point)
    {
        if (!CanEdit || _current == null)
        {
            return;
        }
        if (target == FeedGroup.None)
        {
            DropToWindow(_current, source, point);
        }
        else
        {
            SaveIfFits(_current.Dock(source, target, position));
        }
    }

    internal void DockBack(FeedGroup group, FeedGroup returnTo = FeedGroup.None)
    {
        if (_current == null)
        {
            return;
        }
        FeedGroup target = _surfaces.FirstOrDefault(item => !item.Floating && (item.Groups & returnTo) != 0).Groups;
        if (target == FeedGroup.None)
        {
            target = _surfaces.FirstOrDefault(item =>
                !item.Floating && (item.Groups & FeedGroup.Messages) != 0).Groups;
        }
        if (target == FeedGroup.None)
        {
            target = _surfaces.First(item => !item.Floating).Groups;
        }

        if (((target | group) & FeedGroup.Tools) == 0)
        {
            SaveIfFits(_current.Dock(group, target, DockPosition.Center));
            return;
        }

        WorkspaceLayout next = _current.Dock(group, target, DockPosition.Right);
        if (!Viewport.Fits(next))
        {
            next = _current.Dock(group, target, DockPosition.Bottom);
        }
        SaveIfFits(!Viewport.Fits(next) && EventGroup.IsTool(group) ? _current.RemoveTool(group) : next);
    }

    private void SaveIfFits(WorkspaceLayout next)
    {
        if (!Viewport.Fits(next))
        {
            _toast("当前空间放不下这个拆分，原布局已保留");
        }
        else if (_current != next)
        {
            Save(next, true);
        }
    }

    internal void Save(WorkspaceLayout layout, bool rebuild)
    {
        if (!layout.IsValid())
        {
            return;
        }

        _settings.ChatLayout = _settings.ChatLayout with { Workspace = layout };
        if (rebuild)
        {
            Edited();
        }
        else
        {
            _current = _saved = layout;
            _config = _settings.ChatLayout;
            _mode = WorkspaceMode.Saved;
            LayoutSaved?.Invoke();
        }
    }

    private void Clear()
    {
        _gesture.Clear();
        _content.Children.Clear();
        _surfaces.Clear();
        _panes.Clear();
        _single = null;
        TabHost.Child = null;
        _tabs = null;
        _current = null;
        foreach (PanelWindow window in _windows)
        {
            window.Retire();
        }
        _windows.Clear();
    }

    internal void Close()
    {
        _visible = false;
        UpdateTools();
        Clear();
        _feed.Close();
    }
}
