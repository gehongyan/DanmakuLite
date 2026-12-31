using System.Windows.Threading;
using DanmakuLite.Controls;
using DanmakuLite.Effects;
using DanmakuLite.Models;
using DanmakuLite.Models.Layout;
using DanmakuLite.Models.Settings;
using DanmakuLite.Services.Rooms;
using DanmakuLite.Shell;
using DanmakuLite.Translation;
using DanmakuLite.ViewModels;
using DanmakuLite.ViewModels.Messages;
using DanmakuLite.Views.Workspace;

namespace DanmakuLite.Views;

/// <summary>管理当前房间的消息面板、阅读状态与发送区。</summary>
public partial class ChatView : IRoomChat
{
    internal MessageWorkspace Workspace { get; }
    internal IRoomRankSource? RankSource { get; set; }
    internal ListBox Feed => Workspace.Panes[0].Feed;
    internal event Action<ChatLayout>? LayoutEdited;
    internal event Action? SubscriptionsEdited;
    internal event Action<bool>? OnlyUnreadChanged;
    internal event Action<bool>? ShowComposerChanged;
    internal event Action? PauseChanged;
    internal event Action? SplitChanged;
    internal event Action<string>? PinFailed;
    internal bool Paused { get; private set; }

    private readonly FeedProjection _feed = new();
    private readonly IncomingChatTranslation _incoming = new();
    private readonly HashSet<ChatLine> _queuedTranslations = [];
    private readonly DispatcherTimer _clock = new()
    {
        Interval = TimeSpan.FromMilliseconds(MessageListBox.RefreshIntervalMs)
    };
    private ChatViewModel Model { get; }

    internal Services.Diagnostics.FeedCounters Counters => _feed.Counters;
    private MessageTimeline Timeline => _feed.Timeline;
    private FeedSubscriptions Subscriptions => _feed.Subscriptions;

    internal bool CanFilterUnread => Subscriptions.CanFilterUnread;
    internal bool OnlyUnread => Subscriptions.OnlyUnread;
    internal bool CanMarkCurrentRead { get; private set; }
    internal int TotalUnread { get; private set; }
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

    /// <summary>请求发送指定表情，参数为空时发送当前草稿。</summary>
    public event Action<LiveEmoticon?>? SendRequested;
    /// <summary>用户选择重试房间连接时触发。</summary>
    public event Action? RetryRequested;
    internal event Action<string>? IncomingTranslationFailed;
    internal event Action? LoginRequested;
    /// <summary>当前直播间的输入草稿。</summary>
    public string Draft => Model.Draft;
    /// <summary>是否有尚未完成的发送请求。</summary>
    public bool Sending => Model.Sending;

    // 按开启的选项预留，避免每条进场提示出现、消失都改变窗口尺寸。
    internal double ExtraRowsHeight =>
        (Subscriptions.HasStatistics ? StatisticsPanel.RowHeight + 8 : 0)
        + (Subscriptions.UsesPreview(LiveEventKind.Enter) || Subscriptions.UsesPreview(LiveEventKind.EntryEffect)
         || Subscriptions.UsesPreview(LiveEventKind.GuardEntry) ? 30 : 0);

    /// <summary>创建可在单栏、分栏和迷你模式间切换的聊天视图。</summary>
    public ChatView()
    {
        InitializeComponent();
        Model = DataContext as ChatViewModel ?? throw new InvalidOperationException("缺少聊天视图模型。");
        Workspace = PaneHost.CreateWorkspace(Model, RefreshPanes);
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
        MessageViewport.ResizeStarted += Workspace.StopScrolling;
        MessageViewport.ResizePreview += size => Workspace.SetViewportSize(size, preview: true);
        MessageViewport.ResizeCompleted += size => Workspace.SetViewportSize(size);
        PaneHost.Loaded += SyncViewport;
        PaneHost.SizeChanged += SyncViewport;
        Workspace.Actions.Attach(EntryBar);
        Tabs.Attach(Workspace.Commands);
        Tabs.Selected += SelectFilter;
        StatisticsText.ContextMenuOpening += (_, e) =>
        {
            if (e.OriginalSource is TextBlock cell && cell.ContextMenu == StatisticsText.RankMenu)
            {
                Workspace.Commands.PopulateTool(FeedGroup.Rank, StatisticsText.RankMenu);
            }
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

    private void SyncViewport(object sender, RoutedEventArgs e)
    {
        if (!MessageViewport.IsResizing)
        {
            Workspace.SetViewportSize(PaneHost.RenderSize);
        }
    }

    private void OnTick(object? sender, EventArgs e)
    {
        // 等上一轮追加的弹幕完成布局和滚动，再判断该行是否仍然可见。
        if (_incoming.Enabled)
        {
            _ = _incoming.TickAsync(IsReading);
        }

        Refresh(live: true);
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
        bool senderChanged = Model.ShowNickname != settings.ShowNickname
            || Model.ShowWealthLevel != settings.ShowWealthLevel;
        if (Model.ShowNickname != settings.ShowNickname)
        {
            Workspace.Actions.Dismiss();
        }

        Motion.SetMode(this, settings.AnimationMode);
        if (!Motion.IsEnabledFor(this))
        {
            Workspace.StopScrolling();
        }
        Model.ApplyDisplay(settings, compact);
        Workspace.AudienceList.ShowNames(Model.ShowNickname);
        Workspace.MemberList.ShowNames(Model.ShowNickname);
        _showComposer = settings.ShowComposer;
        Composer.ApplyOptions(settings.Composer);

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
        if (statsChanged || senderChanged || messagesChanged)
        {
            RefreshStatistics();
        }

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
        if (_compact == compact && _inputOnly == inputOnly)
        {
            return;
        }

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
        Composer.Margin = inputOnly ? new Thickness(21, 8, 8, 8)
            : compact ? new Thickness(9, 4, 10, 8) : new Thickness(13, 8, 14, 12);
        EntryBar.Margin = compact ? new Thickness(9, 1, 10, 0) : new Thickness(13, 2, 14, 0);
        UpdateAlert();
        _clock.IsEnabled = IsVisible && !inputOnly;
        Workspace.SetVisible(_clock.IsEnabled);
        if (inputOnly)
        {
            return;
        }

        if (compact && Tabs.All.IsChecked != true)
        {
            Tabs.SelectAll();
        }
        else if (returning)
        {
            _feed.Invalidate();
            Refresh();
        }
    }

    /// <summary>切换房间并绑定对应的消息时间线。</summary>
    /// <param name="room">平台返回的正式房间号。</param>
    /// <param name="timeline">当前会话持有的消息时间线。</param>
    /// <param name="anchorId">主播标识，未知时传零。</param>
    public void Attach(long room, MessageTimeline timeline, long anchorId = 0)
    {
        Workspace.Actions.Dismiss();
        _incoming.Cancel();
        Composer.Attach(room, anchorId);
        _room = room;
        _feed.Attach(timeline, anchorId);
        ResetRankings();
        _live = false;
        _statisticsRevision = -1;
        StatisticsBar.Visibility = Visibility.Collapsed;
        StatisticsText.SetFields([]);
        StatisticsScroll.ScrollToTop();
        _feed.Invalidate();
        ClearPanes();
        Tabs.SelectAll();
        Refresh();
    }

    internal void ResetRankings()
    {
        Workspace.AudienceList.Attach(RankSource, _room, _feed.AnchorId);
        Workspace.MemberList.Attach(RankSource, _room, _feed.AnchorId);
        _statisticsRevision = -1;
    }

    /// <summary>更新开播、登录和连接状态提示。</summary>
    /// <param name="live">房间是否正在直播。</param>
    /// <param name="loggedIn">是否已登录可发送弹幕的账号。</param>
    /// <param name="problem">连接异常提示，空值表示无异常。</param>
    /// <param name="retry">发生异常时是否提供重试入口。</param>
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
        Alert.Visibility = _inputOnly || string.IsNullOrEmpty(AlertText.Text)
            ? Visibility.Collapsed
            : Visibility.Visible;

    void IRoomChat.BindComposer(ComposerSession? session) => Composer.BindSession(session);

    /// <summary>锁定发送操作，保留文本编辑和输入法焦点。</summary>
    /// <param name="emoticon">此次是否发送独立表情。</param>
    public void BeginSend(bool emoticon = false)
    {
        // 在按钮禁用前归还焦点。切换只读会结束输入法组合，只锁发送操作。
        if (IsVisible)
        {
            Compose();
        }

        Composer.BeginSend(emoticon);
    }

    /// <summary>结束发送并按请求结果处理对应的草稿。</summary>
    /// <param name="success">平台是否接受了此次发送。</param>
    public void EndSend(bool success) => Composer.EndSend(success);

    /// <summary>在允许发送时显示并聚焦输入框。</summary>
    public void Compose()
    {
        if (!Composer.CanCompose)
        {
            return;
        }

        if (!_inputOnly && !_showComposer)
        {
            SetComposer(true);
        }

        Composer.Compose();
    }

    /// <summary>关闭表情面板和发送前的译文预览。</summary>
    /// <returns>关闭了任一面板时返回 <see langword="true"/>。</returns>
    public bool CloseComposer() => Composer.CloseComposer();

    private void RetryClick(object sender, RoutedEventArgs e) => RetryRequested?.Invoke();

    private void SelectFilter(FeedGroup? filter)
    {
        _incoming.OnFilterChanged();
        _feed.Filter = filter;
        Workspace.SelectFilter(filter, _compact);
        UpdateEmptyHint();
        Resume();
    }

    private void UpdateTabVisibility() =>
        Tabs.Visibility = _compact || _inputOnly || _split ? Visibility.Collapsed : Visibility.Visible;

    private void UpdateTabs() => Tabs.Display(Workspace.AvailablePanels, Workspace.Commands, _feed);

    private void UpdateEmptyHint() => EmptyHint.Text = Subscriptions.Panels == FeedGroup.None
        ? "请在设置中开启直播事件" : OnlyUnread ? "暂无未读" : _live ? "等待新消息" : "主播未开播";

    private void UpdateCompactFilter(bool compact, bool inputOnly) =>
        ClearUnreadFilter.Visibility = compact && !inputOnly && OnlyUnread ? Visibility.Visible : Visibility.Collapsed;

    private void UpdateComposerVisibility(bool inputOnly)
    {
        bool visible = inputOnly || _showComposer;
        if (!visible)
        {
            Composer.ClosePicker();
        }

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
        if (_showComposer)
        {
            Compose();
        }
    }

    private void UnreadFilterClick(object sender, RoutedEventArgs e) => ToggleUnreadFilter();

    internal void ToggleUnreadFilter()
    {
        if (!CanFilterUnread)
        {
            return;
        }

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
        if (sender is Button { DataContext: ChatLine line })
        {
            SetPin(line, !line.IsPinned);
        }
    }

    private void SetPin(ChatLine line, bool pin)
    {
        if (_feed.SetPin(line, pin) is { } warning)
        {
            PinFailed?.Invoke(warning);
        }
        RefreshPanes();
    }

    internal void MarkCurrentRead()
    {
        if (Workspace.IsSplit)
        {
            MarkAllRead();
        }
        else
        {
            MarkGroupRead(_feed.Filter ?? FeedGroup.Messages);
        }
    }

    internal void MarkAllRead()
    {
        _feed.MarkAllRead();
        RefreshPanes();
    }

    private void MarkGroupRead(FeedGroup groups)
    {
        _feed.MarkRead(groups);
        RefreshPanes();
    }

    private void ClearPanes() => Workspace.ClearMessages();

    private void MarkReadClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: ChatLine line })
        {
            ToggleRead(line);
        }
    }

    private void ToggleRead(ChatLine line)
    {
        _feed.ToggleRead(line);
        RefreshPanes();
    }

    internal void TogglePause()
    {
        bool pause = !Workspace.Panes.Any(pane => pane.Paused);
        foreach (MessagePane pane in Workspace.Panes)
        {
            pane.Paused = pause;
        }

        RefreshPanes();
    }

    private void ResumeClick(object sender, RoutedEventArgs e) => Resume();

    private void Resume()
    {
        foreach (MessagePane pane in Workspace.Panes)
        {
            pane.Paused = false;
        }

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
        if (Workspace.Panes.Any(pane => pane.Paused))
        {
            _incoming.Cancel();
        }

        _feed.Invalidate();
        Refresh();
    }

    private void StatisticsWheel(object sender, MouseWheelEventArgs e)
    {
        if (StatisticsScroll.ScrollableHeight <= 0)
        {
            return;
        }

        StatisticsScroll.ScrollToVerticalOffset(
            StatisticsScroll.VerticalOffset - Math.Sign(e.Delta) * StatisticsPanel.RowHeight);
        e.Handled = true;
    }

    private void RefreshStatistics()
    {
        if (_inputOnly)
        {
            StatisticsBar.Visibility = Visibility.Collapsed;
            return;
        }
        long revision = Timeline.StatisticsRevision;
        if (_statisticsRevision == revision)
        {
            return;
        }

        _statisticsRevision = revision;
        Dictionary<LiveEventKind, string> stats = Timeline.ReadStatistics();
        if (Workspace.Ranking != null)
        {
            Workspace.AudienceList.SetSummary(Timeline.ReadRanking(), stats.ContainsKey(LiveEventKind.Rank));
        }
        (LiveEventKind Key, string)[] fields = stats.OrderBy(pair => pair.Key)
            .Where(pair => pair.Key != LiveEventKind.Rank || Model.ShowNickname && Workspace.Ranking == null)
            .Select(pair => (pair.Key, $"{LiveEventOptions.Label(pair.Key)} {pair.Value}")).ToArray();
        StatisticsText.SetFields(fields);
        StatisticsBar.Visibility = StatisticsText.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    private LiveMessage? RefreshEntrance()
    {
        LiveMessage? latest = _feed.RecentEntrance(!Workspace.IsSplit && !_inputOnly, _live);
        if (!ReferenceEquals(EntryBar.DataContext, latest))
        {
            EntryBar.DataContext = latest;
            if (EntryScroll.VerticalOffset > 0)
            {
                EntryScroll.ScrollToTop();
            }
        }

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
        string name = Model.ShowNickname && !string.IsNullOrWhiteSpace(latest.Nickname) ? latest.Nickname : "";
        bool anchor = ChatLine.IsFromAnchor(latest, _feed.AnchorId);
        int wealth = Model.ShowWealthLevel && !latest.IsAnonymous ? latest.WealthLevel : 0;
        bool unnamed = name.Length == 0 && !anchor;
        // 紧凑窗口缩短动作提示，昵称与标记共用整行宽度，自然换行。
        string action = latest.Event == LiveEventKind.GuardEntry
            ? unnamed ? "有大航海成员进场" : "大航海进场"
            : _compact && (anchor || wealth > 0)
                ? unnamed ? "有观众进场" : "进场"
                : unnamed ? "有观众进入了直播间" : "进入了直播间";
        if (_entryBadges != (anchor, wealth))
        {
            _entryBadges = (anchor, wealth);
            EntryBadges.Children.Clear();
            if (wealth > 0)
            {
                EntryBadges.Children.Add(MessageBadge.Wealth(wealth));
            }
            if (anchor)
            {
                EntryBadges.Children.Add(MessageBadge.Anchor());
            }
        }
        else if (EntryBar.Visibility == Visibility.Visible && EntryName.Text == name && EntryAction.Text == action)
        {
            return latest;
        }

        EntryName.Text = name;
        EntryAction.Text = action;
        EntryBar.Visibility = Visibility.Visible;
        return latest;
    }

    internal void Refresh(bool live = false)
    {
        // 进场提示按收到时间过期，即使消息列表没有更新也要检查。
        LiveMessage? preview = RefreshEntrance();
        if (_inputOnly)
        {
            return;
        }

        RefreshStatistics();
        if (!_feed.Refresh(Workspace.Feeds, Workspace.IsSplit, preview, !IsLoaded || IsVisible))
        {
            return;
        }

        UpdateUnreadCounts();
        UpdatePanes(live);
    }

    private void UpdateUnreadCounts()
    {
        Tabs.UpdateUnread(_feed);

        bool pending = Workspace.Panes.Any(pane => pane.UnreadCount > 0);
        bool action = pending || (Subscriptions.Manual & (_feed.Filter ?? FeedGroup.Messages)) != 0;
        // 当前标签没有变化时，其他分类和浮窗也可能收到或处理消息。
        if (CanMarkCurrentRead != pending || HasReadAction != action || TotalUnread != _feed.TotalUnread)
        {
            CanMarkCurrentRead = pending;
            TotalUnread = _feed.TotalUnread;
            HasReadAction = action;
            ReadActionChanged?.Invoke();
        }

        Workspace.UpdateUnread(Subscriptions.Manual);
    }

    private void UpdatePanes(bool live)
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
        if (live && _incoming.Enabled && _room > 0 && IsVisible)
        {
            bool shared = panes.Count > 1 && (Workspace.AvailablePanels & FeedGroup.Custom) != 0;
            translate = shared ? EnqueueOnce : _incoming.Enqueue;
        }

        bool animate = live && Motion.IsEnabledFor(this)
            && !MessageViewport.IsResizing && !Workspace.IsResizingFloatingWindow;
        foreach (MessagePane pane in panes)
        {
            pane.Update(recalled, translate, OnlyUnread, animate);
        }

        _queuedTranslations.Clear();

        Jump.Content = _feed.Waiting > 0 ? $"↓  {_feed.Waiting} 条新消息" : "↓  回到最新";
        Jump.Visibility = paused ? Visibility.Visible : Visibility.Collapsed;
        bool empty = !Workspace.IsSplit && Workspace.Captions == null
            && Workspace.Ranking == null && Workspace.Members == null
            && Feed.Items.Count == 0 && panes[0].Pinned.Count == 0;
        EmptyHint.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
    }

    private void EnqueueOnce(ChatLine line)
    {
        if (_queuedTranslations.Add(line))
        {
            _incoming.Enqueue(line);
        }
    }
}
