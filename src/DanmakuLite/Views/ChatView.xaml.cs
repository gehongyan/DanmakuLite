using System.Windows.Threading;
using DanmakuLite.Controls;
using DanmakuLite.Models;
using DanmakuLite.Translation;
using DanmakuLite.ViewModels;

namespace DanmakuLite.Views;

public partial class ChatView : UserControl
{
    internal MessageWorkspace Workspace { get; }
    internal ListBox Feed => Workspace.Panes[0].Feed;
    internal event Action<ChatLayout>? LayoutEdited;
    internal event Action? SubscriptionsEdited;
    internal event Action<bool>? OnlyUnreadChanged;
    internal event Action<bool>? ShowComposerChanged;
    internal event Action? PauseChanged;
    internal event Action? SplitChanged;
    internal event Action<string>? PinFailed;
    internal bool Paused { get; private set; }

    private static readonly TimeSpan EntranceLifetime = TimeSpan.FromSeconds(5);
    private readonly FeedProjection _feed = new();
    private readonly IncomingChatTranslation _incoming = new();
    private readonly HashSet<ChatLine> _queuedTranslations = [];
    private readonly DispatcherTimer _clock = new() { Interval = TimeSpan.FromMilliseconds(120) };
    private readonly Dictionary<FeedGroup, MessageTab> _tabs = [];
    private ChatViewModel Model => (ChatViewModel)DataContext;
    private MessageTimeline Timeline => _feed.Timeline;
    private FeedSubscriptions Subscriptions => _feed.Subscriptions;
    private EventGroup[] _customTabs = [];

    internal bool CanFilterUnread => Subscriptions.CanFilterUnread;
    internal bool OnlyUnread => Subscriptions.OnlyUnread;
    internal bool CanMarkCurrentRead { get; private set; }
    internal bool HasReadAction { get; private set; }
    internal event Action? ReadActionChanged;

    private long _statisticsRevision = -1;
    private long _room;
    private (bool Anchor, int Wealth) _entryBadges;
    private bool _split;
    private bool _compact;
    private bool _inputOnly;
    private bool _showComposer = true;
    private bool _live;

    public event Action<LiveEmoticon?>? SendRequested;
    public event Action? RetryRequested;
    internal event Action<string>? IncomingTranslationFailed;
    internal event Action? LoginRequested;
    public string Draft => Model.Draft;
    public bool Sending => Model.Sending;

    // 按开启的选项预留，避免每条进场提示出现、消失都改变窗口尺寸。
    internal double ExtraRowsHeight =>
        (Subscriptions.HasStatistics ? StatisticsPanel.RowHeight + 8 : 0) +
        (Subscriptions.UsesPreview(LiveEventKind.Enter) || Subscriptions.UsesPreview(LiveEventKind.EntryEffect) ||
         Subscriptions.UsesPreview(LiveEventKind.GuardEntry) ? 30 : 0);

    public ChatView()
    {
        InitializeComponent();
        Workspace = new MessageWorkspace(PaneHost, Model, new ChatTemplateSelector(Resources), RefreshPanes);
        InitializeWorkspace();
        Composer.SendRequested += item => SendRequested?.Invoke(item);
        Composer.LoginRequested += () => LoginRequested?.Invoke();
        _incoming.Failed += message => IncomingTranslationFailed?.Invoke(message);
        _clock.Tick += OnTick;
        IsVisibleChanged += OnVisibilityChanged;
        Unloaded += (_, _) => Composer.ClosePicker();
        Configure(new AppSettings(), compact: false);
    }

    private void InitializeWorkspace()
    {
        Workspace.Actions.Attach(EntryBar, Model);
        for (int i = 0; i < EventGroup.BuiltIn.Length; i++)
            RegisterTab(EventGroup.BuiltIn[i].Group, (MessageTab)TabStrip.Children[i + 1]);
        Workspace.Commands.TabRequested += SelectTab;
        AllTab.ContextMenu = new ContextMenu();
        AllTab.ContextMenuOpening += (_, _) => Workspace.Commands.Populate(AllTab.ContextMenu);
        StatisticsText.ContextMenuOpening += (_, e) =>
        {
            if (e.OriginalSource is TextBlock cell && cell.ContextMenu == StatisticsText.RankMenu)
                Workspace.Commands.PopulateTool(FeedGroup.Rank, StatisticsText.RankMenu);
        };
        Workspace.Commands.Changed += settings =>
        {
            Configure(settings, _compact, _inputOnly);
            SubscriptionsEdited?.Invoke();
        };
        Workspace.PanelsChanged += () => _statisticsRevision = -1;
        Workspace.LayoutEdited += layout =>
        {
            Workspace.Commands.Settings.ChatLayout = layout;
            LayoutEdited?.Invoke(layout);
            UpdateTabs();
        };
        Workspace.MarkReadRequested += MarkGroupRead;
        Workspace.UnpinRequested += line => SetPin(line, false);
        Workspace.ReadRequested += ToggleRead;
    }

    private void OnTick(object? sender, EventArgs e)
    {
        // 等上一轮追加的弹幕完成布局和滚动，再判断该行是否仍然可见。
        if (_incoming.Enabled) _ = _incoming.TickAsync(IsReading);
        Refresh(translateNew: true);
    }

    private void OnVisibilityChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        _clock.IsEnabled = IsVisible && !_inputOnly;
        Workspace.SetVisible(_clock.IsEnabled);
        if (_clock.IsEnabled)
        {
            RefreshPanes();
            return;
        }

        _incoming.Cancel();
        _feed.ClearTranslations();
        Composer.ClosePicker();
    }

    internal void ConfigureIncomingTranslation(
        Func<string, CancellationToken, Task<string>>? translate,
        bool showOriginal)
    {
        _incoming.Configure(translate, showOriginal);
        _feed.ClearTranslations();
        // 只翻译开启之后的新弹幕，不把之前的消息发给新服务。
        Refresh();
    }

    private bool IsReading(ChatLine line) => _room != 0 && !_inputOnly && Workspace.Panes.Any(p => p.IsReading(line));

    internal void Configure(AppSettings settings, bool compact, bool inputOnly = false)
    {
        (bool messagesChanged, bool statsChanged) = Subscriptions.Apply(settings, Timeline);
        bool senderChanged = Model.ShowNickname != settings.ShowNickname || Model.ShowWealthLevel != settings.ShowWealthLevel;
        if (Model.ShowNickname != settings.ShowNickname) Workspace.Actions.Dismiss();

        Model.ApplyDisplay(settings, compact);
        _showComposer = settings.ShowComposer;

        // 更新顺序很重要。重排会同步刷新列表，必须先应用当前订阅、路由和样式。
        Workspace.Commands.Settings = settings;
        Workspace.Configure(settings.ChatLayout, _feed.Filter != null || compact, compact,
            Subscriptions.Panels, Subscriptions.HasRank);
        UpdateTabs();
        Workspace.UpdateUnread(Subscriptions.Manual);
        UpdateComposerVisibility(inputOnly);
        UpdateCompactFilter(compact, inputOnly);
        UpdateEmptyHint();

        if (senderChanged)
        {
            _statisticsRevision = -1;
            RefreshEntrance();
        }
        if (statsChanged || senderChanged || messagesChanged) RefreshStatistics();
        if (messagesChanged)
        {
            _incoming.Cancel();
            ClearPanes();
            Resume();
        }

        SetDisplayMode(compact, inputOnly);
    }

    private void SetDisplayMode(bool compact, bool inputOnly)
    {
        if (_compact == compact && _inputOnly == inputOnly) return;
        bool returning = _inputOnly && !inputOnly;
        if (inputOnly)
        {
            _incoming.Cancel();
            _feed.ClearTranslations();
        }
        _compact = compact;
        _inputOnly = inputOnly;
        _statisticsRevision = -1;
        RefreshStatistics();
        RefreshEntrance();
        UpdateTabVisibility();
        Composer.SetInputOnly(inputOnly);
        Messages.Visibility = inputOnly ? Visibility.Collapsed : Visibility.Visible;
        Composer.Margin = inputOnly ? new Thickness(21, 8, 8, 8) :
            compact ? new Thickness(9, 4, 10, 8) : new Thickness(13, 8, 14, 12);
        EntryBar.Margin = compact ? new Thickness(9, 1, 10, 0) : new Thickness(13, 2, 14, 0);
        UpdateAlert();
        _clock.IsEnabled = IsVisible && !inputOnly;
        Workspace.SetVisible(_clock.IsEnabled);
        if (inputOnly) return;
        if (compact && AllTab.IsChecked != true) AllTab.IsChecked = true;
        else if (returning)
        {
            _feed.Invalidate();
            Refresh();
        }
    }

    public void Attach(long room, MessageTimeline timeline, long anchorId = 0)
    {
        Workspace.Actions.Dismiss();
        _incoming.Cancel();
        Composer.Attach(room);
        _room = room;
        _feed.Attach(timeline, anchorId);
        _live = false;
        _statisticsRevision = -1;
        StatisticsBar.Visibility = Visibility.Collapsed;
        StatisticsText.SetFields([]);
        StatisticsScroll.ScrollToTop();
        _feed.Invalidate();
        ClearPanes();
        AllTab.IsChecked = true;
        Refresh();
    }

    public void Status(bool live, bool loggedIn, string? problem = null, bool retry = true)
    {
        _live = live && string.IsNullOrEmpty(problem);
        RefreshEntrance();
        Composer.SetLoggedIn(loggedIn);
        UpdateEmptyHint();
        AlertText.Text = problem;
        UpdateAlert();
        Retry.Visibility = retry ? Visibility.Visible : Visibility.Collapsed;
        Retry.Content = loggedIn ? "重试" : "登录";
    }

    private void UpdateAlert() =>
        Alert.Visibility = _inputOnly || string.IsNullOrEmpty(AlertText.Text) ? Visibility.Collapsed : Visibility.Visible;

    public void BeginSend(bool emoticon = false)
    {
        // 在按钮禁用前归还焦点。切换只读会结束输入法组合，只锁发送操作。
        if (IsVisible) Compose();
        Composer.BeginSend(emoticon);
    }

    public void EndSend(bool success) => Composer.EndSend(success);

    public void Compose()
    {
        if (!Composer.CanCompose) return;
        if (!_inputOnly && !_showComposer) SetComposer(true);
        Composer.Compose();
    }

    public bool CloseComposer() => Composer.CloseComposer();

    private void RetryClick(object sender, RoutedEventArgs e) => RetryRequested?.Invoke();

    private void RegisterTab(FeedGroup group, MessageTab tab)
    {
        _tabs.Add(group, tab);
        tab.Tag = group;
        tab.ContextMenu = new ContextMenu();
        tab.ContextMenuOpening += (_, _) => Workspace.Commands.PopulateCategory(group, tab.ContextMenu);
        tab.ToolTip = "右键管理分类，滚轮横向浏览";
    }

    private void SelectTab(FeedGroup group)
    {
        if (_tabs.TryGetValue(group, out var tab) && tab.Visibility == Visibility.Visible)
        {
            tab.IsChecked = true;
            tab.BringIntoView();
        }
    }

    private void FilterChanged(object sender, RoutedEventArgs e)
    {
        if (!IsInitialized || e.OriginalSource is not MessageTab tab) return;
        _incoming.OnFilterChanged();
        _feed.Filter = tab.Tag is FeedGroup group ? group : null;
        Workspace.SelectFilter(_feed.Filter != null || _compact, (_feed.Filter ?? FeedGroup.None) & FeedGroup.Tools);
        tab.BringIntoView();
        UpdateEmptyHint();
        ClearPanes();
        Resume();
    }

    private void TabWheel(object sender, MouseWheelEventArgs e)
    {
        if (TabScroll.ScrollableWidth <= 0) return;
        TabScroll.ScrollToHorizontalOffset(TabScroll.HorizontalOffset - Math.Sign(e.Delta) * 100);
        e.Handled = true;
    }

    private void UpdateTabVisibility() =>
        Tabs.Visibility = _compact || _inputOnly || _split ? Visibility.Collapsed : Visibility.Visible;

    private void UpdateTabs()
    {
        var groups = Workspace.Commands.Settings.ChatLayout.Groups;
        if (!ReferenceEquals(_customTabs, groups))
        {
            foreach (var previous in _customTabs)
            {
                if (groups.Any(item => item.Id == previous.Id)) continue;
                if (_feed.Filter == previous.Id) AllTab.IsChecked = true;
                TabStrip.Children.Remove(_tabs[previous.Id]);
                _tabs.Remove(previous.Id);
            }
            foreach (var item in groups)
            {
                if (!_tabs.TryGetValue(item.Id, out var tab))
                {
                    tab = new MessageTab { Style = (Style)Resources["Tab"] };
                    RegisterTab(item.Id, tab);
                    tab.Unread = _feed.Unread(item.Id);
                    TabStrip.Children.Add(tab);
                }
                tab.Content = item.Name;
            }
            _customTabs = groups;
        }
        foreach (var (group, tab) in _tabs)
        {
            bool visible = (Workspace.AvailablePanels & group) != 0;
            tab.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
            if (!visible && tab.IsChecked == true) AllTab.IsChecked = true;
        }
    }

    private void UpdateEmptyHint() => EmptyHint.Text = Subscriptions.Panels == FeedGroup.None
        ? "请在设置中开启直播事件" : OnlyUnread ? "暂无未读" : _live ? "等待新消息" : "主播未开播";

    private void UpdateCompactFilter(bool compact, bool inputOnly) =>
        ClearUnreadFilter.Visibility = compact && !inputOnly && OnlyUnread ? Visibility.Visible : Visibility.Collapsed;

    private void UpdateComposerVisibility(bool inputOnly)
    {
        bool visible = inputOnly || _showComposer;
        if (!visible) Composer.ClosePicker();
        Composer.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        ExpandComposer.Visibility = !visible ? Visibility.Visible : Visibility.Collapsed;
    }

    private void SetComposer(bool show)
    {
        _showComposer = show;
        UpdateComposerVisibility(_inputOnly);
        ShowComposerChanged?.Invoke(show);
    }

    private void ToggleComposerClick(object sender, RoutedEventArgs e) => ToggleComposer();

    internal void ToggleComposer()
    {
        SetComposer(!_showComposer);
        if (_showComposer) Compose();
    }

    private void UnreadFilterClick(object sender, RoutedEventArgs e) => ToggleUnreadFilter();

    internal void ToggleUnreadFilter()
    {
        if (!CanFilterUnread) return;
        Subscriptions.OnlyUnread = !OnlyUnread;
        OnlyUnreadChanged?.Invoke(OnlyUnread);
        UpdateCompactFilter(_compact, _inputOnly);
        UpdateEmptyHint();
        _incoming.OnFilterChanged();
        ClearPanes();
        Resume();
    }

    private void PinMessageClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: ChatLine line }) SetPin(line, !line.IsPinned);
    }

    private void SetPin(ChatLine line, bool pin)
    {
        if (!Model.ShowMessagePins) return;
        if (Timeline.SetPinned(line.Entry, pin)) line.NotifyPinChanged();
        else if (pin)
            PinFailed?.Invoke(line.Entry.IsInvalidated ? "这条消息已失效" :
                $"最多可置顶 {MessageTimeline.PinLimit} 条，请先取消一些置顶");
        RefreshPanes();
    }

    internal void MarkCurrentRead() => MarkGroupRead(_feed.Filter ?? FeedGroup.Messages);

    internal void MarkAllRead() => MarkGroupRead(FeedGroup.Messages);

    private void MarkGroupRead(FeedGroup groups)
    {
        _feed.MarkRead(groups);
        RefreshPanes();
    }

    private void ClearPanes()
    {
        foreach (MessagePane pane in Workspace.Panes) pane.Clear();
    }

    private void MarkReadClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: ChatLine line }) ToggleRead(line);
    }

    private void ToggleRead(ChatLine line)
    {
        if (!line.CanMarkRead) return;
        line.Seen = !line.IsMarkedRead;
        Timeline.SetRead(line.Entry, !line.IsMarkedRead);
        line.NotifyReadChanged();
        RefreshPanes();
    }

    internal void TogglePause()
    {
        bool pause = !Workspace.Panes.Any(pane => pane.Paused);
        foreach (var pane in Workspace.Panes) pane.Paused = pause;
        RefreshPanes();
    }

    private void ResumeClick(object sender, RoutedEventArgs e) => Resume();

    private void Resume()
    {
        foreach (var pane in Workspace.Panes) pane.Paused = false;
        RefreshPanes();
    }

    private void RefreshPanes()
    {
        // 分栏取决于工作台实际可用的空间，缩窄或仅剩一个可用分类时恢复单栏操作。
        if (_split != Workspace.IsSplit)
        {
            _split = Workspace.IsSplit;
            UpdateTabVisibility();
            SplitChanged?.Invoke();
        }
        if (Workspace.Panes.Any(pane => pane.Paused)) _incoming.Cancel();
        _feed.Invalidate();
        Refresh();
    }

    private void StatisticsWheel(object sender, MouseWheelEventArgs e)
    {
        if (StatisticsScroll.ScrollableHeight <= 0) return;
        StatisticsScroll.ScrollToVerticalOffset(StatisticsScroll.VerticalOffset - Math.Sign(e.Delta) * StatisticsPanel.RowHeight);
        e.Handled = true;
    }

    private void RefreshStatistics()
    {
        if (_inputOnly)
        {
            StatisticsBar.Visibility = Visibility.Collapsed;
            return;
        }
        var revision = Timeline.StatisticsRevision;
        if (_statisticsRevision == revision) return;
        _statisticsRevision = revision;
        var stats = Timeline.ReadStatistics();
        Workspace.Ranking?.Display(Timeline.ReadRanking(), stats.ContainsKey(LiveEventKind.Rank), Model.ShowNickname);
        var fields = stats.OrderBy(pair => pair.Key)
            .Where(pair => pair.Key != LiveEventKind.Rank || Model.ShowNickname && Workspace.Ranking == null)
            .Select(pair => (pair.Key, $"{LiveEventOptions.Label(pair.Key)} {pair.Value}")).ToArray();
        StatisticsText.SetFields(fields);
        StatisticsBar.Visibility = StatisticsText.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    private LiveMessage? RefreshEntrance()
    {
        LiveMessage? latest = null;
        if (!Workspace.IsSplit && _live && !_inputOnly && !OnlyUnread && _feed.Filter == null)
        {
            // 只在使用单行预览的进场类型中取最近一条，手动已读的进场留在列表中。
            bool enter = Subscriptions.UsesPreview(LiveEventKind.Enter);
            bool effect = Subscriptions.UsesPreview(LiveEventKind.EntryEffect);
            bool guard = Subscriptions.UsesPreview(LiveEventKind.GuardEntry);
            if (enter || effect || guard)
                latest = Timeline.RecentEntrance(EntranceLifetime, enter, effect, guard);
        }
        if (!ReferenceEquals(EntryBar.Tag, latest)) EntryBar.Tag = latest;
        if (latest == null)
        {
            if (EntryBar.Visibility != Visibility.Collapsed)
            {
                EntryBar.Visibility = Visibility.Collapsed;
                EntryName.Text = EntryAction.Text = "";
                EntryBadges.Children.Clear();
                _entryBadges = default;
            }
            return null;
        }
        var name = Model.ShowNickname && !string.IsNullOrWhiteSpace(latest.Nickname) ? latest.Nickname : "";
        bool anchor = ChatLine.IsFromAnchor(latest, _feed.AnchorId);
        int wealth = Model.ShowWealthLevel && !latest.IsAnonymous ? latest.WealthLevel : 0;
        bool unnamed = name.Length == 0 && !anchor;
        // 紧凑窗口优先保留昵称，避免两枚标记和完整进场文案把名字挤成省略号。
        var action = latest.Event == LiveEventKind.GuardEntry
            ? unnamed ? "有大航海成员进场" : "大航海进场"
            : _compact && (anchor || wealth > 0)
                ? unnamed ? "有观众进场" : "进场"
                : unnamed ? "有观众进入了直播间" : "进入了直播间";
        if (_entryBadges != (anchor, wealth))
        {
            _entryBadges = (anchor, wealth);
            EntryBadges.Children.Clear();
            if (anchor) EntryBadges.Children.Add(MessageBadge.Anchor());
            if (wealth > 0) EntryBadges.Children.Add(MessageBadge.Wealth(wealth));
        }
        else if (EntryBar.Visibility == Visibility.Visible && EntryName.Text == name && EntryAction.Text == action) return latest;
        EntryName.Text = name;
        EntryAction.Text = action;
        EntryBar.Visibility = Visibility.Visible;
        return latest;
    }

    internal void Refresh(bool translateNew = false)
    {
        // 单行提示按收到时间过期，即使消息列表没有更新也要检查。
        LiveMessage? preview = RefreshEntrance();
        if (_inputOnly) return;

        RefreshStatistics();
        if (!_feed.Refresh(Workspace.Feeds, Workspace.IsSplit, preview, !IsLoaded || IsVisible)) return;

        UpdateUnreadCounts();
        UpdatePanes(translateNew);
    }

    private void UpdateUnreadCounts()
    {
        foreach ((FeedGroup id, MessageTab tab) in _tabs) tab.Unread = _feed.Unread(id);
        AllTab.Unread = _feed.TotalUnread;

        bool pending = Workspace.Panes.Any(pane => pane.UnreadCount > 0);
        bool action = pending || (Subscriptions.Manual & (_feed.Filter ?? FeedGroup.Messages)) != 0;
        if (CanMarkCurrentRead != pending || HasReadAction != action)
        {
            CanMarkCurrentRead = pending;
            HasReadAction = action;
            ReadActionChanged?.Invoke();
        }

        Workspace.UpdateUnread(Subscriptions.Manual);
    }

    private void UpdatePanes(bool translateNew)
    {
        IReadOnlyList<MessagePane> panes = Workspace.Panes;
        bool paused = panes.Any(pane => pane.Paused);
        if (Paused != paused)
        {
            Paused = paused;
            PauseChanged?.Invoke();
        }

        HashSet<string>? recalled = paused ? Timeline.ReadRecalledIds() : null;
        Action<ChatLine>? translate = null;
        if (translateNew && _incoming.Enabled && _room > 0 && IsVisible)
        {
            bool shared = panes.Count > 1 && (Workspace.AvailablePanels & FeedGroup.Custom) != 0;
            translate = shared ? EnqueueOnce : _incoming.Enqueue;
        }

        foreach (MessagePane pane in panes) pane.Update(recalled, translate, OnlyUnread);
        _queuedTranslations.Clear();

        Jump.Content = _feed.Waiting > 0 ? $"↓  {_feed.Waiting} 条新消息" : "↓  回到最新";
        Jump.Visibility = paused ? Visibility.Visible : Visibility.Collapsed;
        bool empty = !Workspace.IsSplit && Workspace.Captions == null && Workspace.Ranking == null &&
            Feed.Items.Count == 0 && panes[0].Pinned.Count == 0;
        EmptyHint.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
    }

    private void EnqueueOnce(ChatLine line)
    {
        if (_queuedTranslations.Add(line)) _incoming.Enqueue(line);
    }
}
