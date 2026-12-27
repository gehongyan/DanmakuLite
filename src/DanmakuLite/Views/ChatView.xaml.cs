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
    private readonly Dictionary<long, string> _drafts = [];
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
    private bool _canSend;
    private bool _loggedIn;
    private bool _live;
    private string? _pendingDraft;
    private Func<string, CancellationToken, Task<string>>? _translateDraft;
    private CancellationTokenSource? _draftRequest;
    private bool _draftUsesGoogle;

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
        InitializeComposer();
        _incoming.Failed += message => IncomingTranslationFailed?.Invoke(message);
        _clock.Tick += OnTick;
        IsVisibleChanged += OnVisibilityChanged;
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

    private void InitializeComposer()
    {
        EmojiPanel.Selected += SelectEmoticon;
        // 输入法开始组词时，TextChanged 可能还没触发。此后不能用上条发送失败的草稿覆盖输入。
        TextCompositionManager.AddPreviewTextInputStartHandler(Input, (_, _) => _pendingDraft = null);
        Input.TextChanged += (_, _) =>
        {
            _pendingDraft = null;
            CloseDraftPreview();
            UpdateComposerActions();
        };
        Unloaded += (_, _) => CloseDraftPreview();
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
        ClosePicker();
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
        Messages.Visibility = EmojiButton.Visibility = inputOnly ? Visibility.Collapsed : Visibility.Visible;
        Composer.Margin = inputOnly ? new Thickness(21, 8, 8, 8) :
            compact ? new Thickness(9, 4, 10, 8) : new Thickness(13, 8, 14, 12);
        EntryBar.Margin = compact ? new Thickness(9, 1, 10, 0) : new Thickness(13, 2, 14, 0);
        UpdateAlert();
        _clock.IsEnabled = IsVisible && !inputOnly;
        Workspace.SetVisible(_clock.IsEnabled);
        if (inputOnly) ClosePicker();
        else if (compact && AllTab.IsChecked != true) AllTab.IsChecked = true;
        else if (returning)
        {
            _feed.Invalidate();
            Refresh();
        }
    }

    internal void ShowSendConfirmation(bool show)
    {
        SendIcon.Visibility = show ? Visibility.Collapsed : Visibility.Visible;
        SentIcon.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
    }

    public void Attach(long room, MessageTimeline timeline, long anchorId = 0)
    {
        Workspace.Actions.Dismiss();
        _incoming.Cancel();
        if (_room != 0 && Model.Draft.Length > 0) _drafts[_room] = Model.Draft;
        else _drafts.Remove(_room);
        if (room == 0) _drafts.Clear();
        while (_drafts.Count > 50) _drafts.Remove(_drafts.Keys.First());
        _room = room;
        _feed.Attach(timeline, anchorId);
        _live = false;
        EmojiPanel.ForgetSelection();
        _statisticsRevision = -1;
        StatisticsBar.Visibility = Visibility.Collapsed;
        StatisticsText.SetFields([]);
        StatisticsScroll.ScrollToTop();
        _pendingDraft = null;
        Model.Draft = _drafts.GetValueOrDefault(room, "");
        Model.Sending = false;
        _feed.Invalidate();
        ClearPanes();
        ClosePicker();
        ShowSendConfirmation(false);
        AllTab.IsChecked = true;
        Refresh();
    }

    public void Status(bool live, bool loggedIn, string? problem = null, bool retry = true)
    {
        _live = live && string.IsNullOrEmpty(problem);
        RefreshEntrance();
        if (!loggedIn) ClosePicker();
        if (!loggedIn) EmojiPanel.ForgetSelection();
        _loggedIn = loggedIn;
        Composer.IsEnabled = _canSend = loggedIn;
        TextEntry.Visibility = loggedIn ? Visibility.Visible : Visibility.Collapsed;
        LoginPrompt.Visibility = loggedIn ? Visibility.Collapsed : Visibility.Visible;
        Model.Placeholder = "发条弹幕…";
        UpdateEmptyHint();
        AlertText.Text = problem;
        UpdateAlert();
        Retry.Visibility = retry ? Visibility.Visible : Visibility.Collapsed;
        Retry.Content = loggedIn ? "重试" : "登录";
        UpdateComposerActions();
    }

    private void UpdateAlert() =>
        Alert.Visibility = _inputOnly || string.IsNullOrEmpty(AlertText.Text) ? Visibility.Collapsed : Visibility.Visible;

    public void BeginSend(bool emoticon = false)
    {
        // 在按钮禁用前归还焦点。切换只读会让 WPF 结束输入法组合，只锁发送操作。
        if (IsVisible) Compose();
        Model.Sending = true;
        ShowSendConfirmation(false);
        CloseDraftPreview();
        if (!emoticon)
        {
            var draft = Model.Draft;
            Model.Draft = "";
            _drafts.Remove(_room);
            _pendingDraft = draft;
        }
        UpdateComposerActions();
    }

    public void EndSend(bool success)
    {
        if (!success && _pendingDraft is { } draft)
        {
            Model.Draft = draft;
            Input.CaretIndex = draft.Length;
        }
        _pendingDraft = null;
        Model.Sending = false;
        UpdateComposerActions();
    }

    internal void ConfigureDraftTranslation(Func<string, CancellationToken, Task<string>>? translate, bool google)
    {
        CloseDraftPreview();
        _translateDraft = translate;
        _draftUsesGoogle = google;
        UpdateComposerActions();
    }

    private void UpdateComposerActions()
    {
        bool canAct = _canSend && !Sending && DraftPreview.Visibility != Visibility.Visible;
        EmojiButton.IsEnabled = Send.IsEnabled = canAct;
        TranslateDraft.Visibility = _loggedIn && _translateDraft != null ? Visibility.Visible : Visibility.Collapsed;
        TranslateDraft.IsEnabled = canAct && _translateDraft != null && !string.IsNullOrWhiteSpace(Input.Text);
    }

    private async void TranslateDraftClick(object sender, RoutedEventArgs e) => await PreviewDraftAsync();

    internal async Task PreviewDraftAsync()
    {
        if (!TranslateDraft.IsEnabled || _room == 0 || _translateDraft is not { } translate) return;
        ClosePicker();
        using var request = _draftRequest = new CancellationTokenSource();
        DraftOriginal.Text = Input.Text;
        DraftResult.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
        DraftResult.Text = "正在翻译…";
        DraftPreview.Visibility = Visibility.Visible;
        DraftPopup.IsOpen = IsVisible;
        OriginalScroll.ScrollToHome();
        TranslationScroll.ScrollToHome();
        UpdateComposerActions();
        try
        {
            var translated = await translate(DraftOriginal.Text.Trim(), request.Token);
            // 网络请求即使在取消后才返回，也不得覆盖新的草稿或预览。
            if (_draftRequest != request) return;
            if (string.IsNullOrWhiteSpace(translated)) throw new InvalidOperationException("未返回译文，请重试。");
            DraftResult.Text = translated.Trim().ReplaceLineEndings(" ");
            DraftResult.SetResourceReference(TextBlock.ForegroundProperty, "Ink");
            DraftGoogleBadge.Visibility = _draftUsesGoogle ? Visibility.Visible : Visibility.Collapsed;
            AdoptTranslation.IsEnabled = true;
        }
        catch (Exception error)
        {
            if (_draftRequest != request) return;
            DraftResult.SetResourceReference(TextBlock.ForegroundProperty, "Gold");
            DraftResult.Text = error is InvalidOperationException ? error.Message : "翻译失败，请检查翻译设置或稍后重试。";
        }
        finally
        {
            if (_draftRequest == request) _draftRequest = null;
        }
    }

    private void AdoptTranslationClick(object sender, RoutedEventArgs e)
    {
        if (!AdoptTranslation.IsEnabled || !_canSend || Sending || Input.Text != DraftOriginal.Text) return;
        var translated = DraftResult.Text;
        CloseDraftPreview();
        Model.Draft = translated;
        if (IsVisible) Input.Focus();
        Input.CaretIndex = translated.Length;
    }

    private void CancelTranslationClick(object sender, RoutedEventArgs e)
    {
        CloseDraftPreview();
        if (_canSend && IsVisible) Input.Focus();
    }

    private void DraftPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape) return;
        e.Handled = true;
        CancelTranslationClick(sender, e);
    }

    private void DraftPopupClosed(object? sender, EventArgs e)
    {
        if (!DraftPopup.IsOpen) CloseDraftPreview();
    }

    private void CloseDraftPreview()
    {
        if (DraftPreview.Visibility != Visibility.Visible) return;
        var pending = _draftRequest;
        _draftRequest = null;
        DraftPreview.Visibility = Visibility.Collapsed;
        DraftPopup.IsOpen = false;
        AdoptTranslation.IsEnabled = false;
        DraftGoogleBadge.Visibility = Visibility.Collapsed;
        DraftOriginal.Text = DraftResult.Text = "";
        UpdateComposerActions();
        pending?.Cancel();
    }

    public void Compose()
    {
        if (!_canSend || Input.IsKeyboardFocused) return;
        if (!_inputOnly && !_showComposer) SetComposer(true);
        Input.Focus();
        Input.CaretIndex = Model.Draft.Length;
    }

    public bool CloseComposer()
    {
        if (EmojiPanel.Visibility != Visibility.Visible && DraftPreview.Visibility != Visibility.Visible) return false;
        ClosePicker();
        return true;
    }

    internal void ClosePicker()
    {
        CloseDraftPreview();
        if (EmojiPanel.Visibility != Visibility.Visible) return;
        EmojiPanel.Visibility = Visibility.Collapsed;
        EmojiPopup.IsOpen = false;
        EmojiPanel.Reset();
    }

    private void SelectEmoticon(LiveEmoticon item)
    {
        if (EmojiPanel.Visibility != Visibility.Visible || !_canSend || !_loggedIn || Sending) return;
        ClosePicker();
        SendRequested?.Invoke(item);
    }

    private void PickerClosed(object? sender, EventArgs e)
    {
        if (EmojiPanel.Visibility == Visibility.Visible && !EmojiPopup.IsOpen) ClosePicker();
    }

    private void PickerKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape) return;
        e.Handled = true;
        ClosePicker();
        Compose();
    }

    private void InputKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        e.Handled = true;
        if (!e.IsRepeat) SendClick(sender, e);
    }

    private void SendClick(object sender, RoutedEventArgs e)
    {
        if (DraftPreview.Visibility == Visibility.Visible) return;
        ClosePicker();
        if (!Sending && _canSend) SendRequested?.Invoke(null);
    }

    private void RetryClick(object sender, RoutedEventArgs e) => RetryRequested?.Invoke();

    private void LoginClick(object sender, RoutedEventArgs e)
    {
        if (!_loggedIn && !Sending) LoginRequested?.Invoke();
    }

    private async void EmojiClick(object sender, RoutedEventArgs e)
    {
        if (_inputOnly || !_canSend || Sending || _room == 0 || DraftPreview.Visibility == Visibility.Visible) return;
        if (EmojiPanel.Visibility == Visibility.Visible) { ClosePicker(); return; }
        EmojiPanel.Visibility = Visibility.Visible;
        EmojiPopup.IsOpen = IsVisible;
        await EmojiPanel.LoadAsync(_room);
    }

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
        if (!visible) ClosePicker();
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
