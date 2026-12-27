using System.Runtime.CompilerServices;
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
    private static readonly LiveEventKind[] EventKinds = Enum.GetValues<LiveEventKind>()
        .Where(LiveEventOptions.IsConfigurable).ToArray();
    private static readonly LiveEventKind[] ImportantEvents =
        [LiveEventKind.Gift, LiveEventKind.SuperChat, LiveEventKind.Guard, LiveEventKind.GuardRenew];
    private LiveEventKind[] _retained = [];
    private readonly Dictionary<LiveEventKind, ReadMode> _readModes = [];
    private ReadMode ModeFor(LiveEventKind kind) => _readModes.GetValueOrDefault(kind, ReadMode.OnDisplay);
    private bool UsesPreview(LiveEventKind kind) => _visibleEvents.Contains(kind) && ModeFor(kind) != ReadMode.Manual;
    // 同一条时间线记录在各标签间复用。弱键让被时间线淘汰的消息和译文一起释放。
    private readonly ConditionalWeakTable<TimelineEntry, ChatLine> _chatLines = new();
    private readonly IncomingChatTranslation _incoming = new();
    private readonly DispatcherTimer _clock = new() { Interval = TimeSpan.FromMilliseconds(120) };
    private readonly Dictionary<long, string> _drafts = [];
    private ChatViewModel Model => (ChatViewModel)DataContext;
    private MessageTimeline _timeline = new();
    private readonly List<TimelineEntry> _snapshot = [];
    private HashSet<LiveEventKind> _visibleEvents = EventKinds.Where(LiveEventOptions.DefaultVisible).ToHashSet();
    private bool _captainEntriesOnly;
    private FeedGroup _available;
    private FeedGroup _manual;
    private readonly Dictionary<FeedGroup, MessageTab> _tabs = [];
    private readonly int[] _counts = new int[32];
    private EventGroup[] _customTabs = [];
    internal bool CanFilterUnread => _canFilterUnread;
    internal bool OnlyUnread => _onlyUnread;
    internal bool CanMarkCurrentRead { get; private set; }
    internal bool HasReadAction { get; private set; }
    internal event Action? ReadActionChanged;
    private readonly Dictionary<LiveEventKind, FeedGroup> _routes = [];
    private long _statisticsRevision = -1;
    private FeedGroup? _filter;
    private long _room;
    private long _anchorId;
    private (bool Anchor, int Wealth) _entryBadges;
    private long _revision = -1;
    private bool _split;
    private bool _compact;
    private bool _inputOnly;
    private bool _showComposer = true;
    private bool _canFilterUnread;
    private bool _onlyUnread;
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
        (_visibleEvents.Any(LiveEventOptions.IsStatistic) ? StatisticsPanel.RowHeight + 8 : 0) +
        (UsesPreview(LiveEventKind.Enter) || UsesPreview(LiveEventKind.EntryEffect) || UsesPreview(LiveEventKind.GuardEntry) ? 30 : 0);

    public ChatView()
    {
        InitializeComponent();
        Workspace = new MessageWorkspace(PaneHost, Model, new ChatTemplateSelector(Resources), RefreshPanes);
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
        _incoming.Failed += message => IncomingTranslationFailed?.Invoke(message);
        _clock.Tick += (_, _) =>
        {
            // 等上一轮追加的弹幕完成布局和滚动，再判断该行是否仍然可见。
            _ = _incoming.TickAsync(IsReading);
            Refresh(translateNew: true);
        };
        IsVisibleChanged += (_, _) =>
        {
            _clock.IsEnabled = IsVisible && !_inputOnly;
            Workspace.SetVisible(_clock.IsEnabled);
            if (_clock.IsEnabled) RefreshPanes();
            else
            {
                _incoming.Cancel();
                ClearTranslations();
                ClosePicker();
            }
        };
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
        // 控件可在加载用户配置前挂接时间线，初始布局和读法与观众预设保持一致。
        Configure(new AppSettings(), compact: false);
    }

    internal void ConfigureIncomingTranslation(Func<string, CancellationToken, Task<string>>? translate,
        bool google, bool showOriginal = false)
    {
        _incoming.Configure(translate, showOriginal);
        ClearTranslations();
        // 只翻译开启之后的新弹幕，不把之前的消息发给新服务。
        Refresh();
    }

    private void ClearTranslations()
    {
        foreach (var (_, line) in _chatLines)
            if (line.Translation != null) line.SetTranslation(null);
    }

    private bool IsReading(ChatLine line) => _room != 0 && !_inputOnly && Workspace.Panes.Any(p => p.IsReading(line));

    internal void Configure(AppSettings settings, bool compact, bool inputOnly = false)
    {
        // 设置页复用同一对象。截取生效值，识别单项修改，避免在每次刷新时解析配置。
        bool modeChanged = false;
        foreach (var kind in EventKinds)
        {
            if (LiveEventOptions.IsStatistic(kind)) continue;
            var mode = settings.GetReadMode(kind);
            if (ModeFor(kind) == mode) continue;
            _readModes[kind] = mode;
            modeChanged = true;
        }
        // 全部静默时暂停筛选，切回有未读的模式后沿用原选择。
        _canFilterUnread = settings.CanFilterUnread;
        bool onlyUnread = _canFilterUnread && settings.OnlyUnread;
        bool filterChanged = _onlyUnread != onlyUnread || Model.ShowMessagePins != settings.ShowMessagePins;
        Model.ShowMessagePins = settings.ShowMessagePins;
        _onlyUnread = onlyUnread;
        _showComposer = settings.ShowComposer;
        LiveEventKind[] retained = settings.KeepImportantUnread
            ? ImportantEvents.Where(kind => ModeFor(kind) == ReadMode.Manual).ToArray() : [];
        if (!_retained.AsSpan().SequenceEqual(retained))
        {
            _retained = retained;
            _timeline.SetRetainedEvents(retained);
            modeChanged = true;
        }
        var visible = EventKinds.Where(settings.IsEventVisible).ToHashSet();
        bool rankChanged = _captainEntriesOnly != settings.CaptainEntriesOnly;
        bool visibilityChanged = rankChanged || !_visibleEvents.SetEquals(visible);
        bool updateFeed = rankChanged || visibilityChanged && EventKinds.Any(kind =>
            !LiveEventOptions.IsStatistic(kind) && visible.Contains(kind) != _visibleEvents.Contains(kind));
        if (visibilityChanged)
        {
            _visibleEvents = visible;
            _captainEntriesOnly = settings.CaptainEntriesOnly;
            _timeline.SetVisibleEvents(visible, _captainEntriesOnly);
        }
        // 重排会同步刷新列表。先应用事件开关，然后再移除已没有内容来源的面板和标签。
        _available = _manual = FeedGroup.None;
        _routes.Clear();
        var panels = FeedGroup.None;
        foreach (var kind in visible)
        {
            var group = LiveEventOptions.Feed(kind);
            if (group == FeedGroup.None) continue;
            _available |= group;
            var route = settings.ChatLayout.Route(kind);
            _routes[kind] = route;
            panels |= route;
            if (ModeFor(kind) == ReadMode.Manual) _manual |= route;
        }
        Workspace.Commands.Settings = settings;
        Workspace.Configure(settings.ChatLayout, _filter != null || compact, compact, panels, visible.Contains(LiveEventKind.Rank));
        UpdateTabs();
        Workspace.UpdateUnread(_manual);
        UpdateComposerVisibility(compact, inputOnly);
        UpdateCompactFilter(compact, inputOnly);
        UpdateEmptyHint();
        Model.ShowTime = settings.ShowTime;
        if (Model.ShowNickname != settings.ShowNickname || Model.ShowWealthLevel != settings.ShowWealthLevel)
        {
            if (Model.ShowNickname != settings.ShowNickname) Workspace.Actions.Dismiss();
            Model.ShowNickname = settings.ShowNickname;
            Model.ShowWealthLevel = settings.ShowWealthLevel;
            _statisticsRevision = -1;
            RefreshStatistics();
            RefreshEntrance();
        }
        Model.ShowMedals = settings.ShowMedals;
        Model.ShowMedalLevel = settings.ShowMedalLevel;
        Model.ShowGuardIcon = settings.ShowGuardIcon;
        Model.ShowEmoticons = settings.ShowEmoticons;
        Model.ShowGiftIcon = settings.ShowGiftIcon;
        Model.ShowGiftCount = settings.ShowGiftCount;
        Model.ShowGiftPrice = settings.ShowGiftPrice;
        Model.ShowBlindBox = settings.ShowBlindBox;
        Model.ShowSuperChatLabel = settings.ShowSuperChatLabel;
        Model.ShowSuperChatPrice = settings.ShowSuperChatPrice;
        Model.TextSize = settings.FontSize - (compact ? 1 : 0);
        if (modeChanged || filterChanged || visibilityChanged)
        {
            RefreshStatistics();
            if (updateFeed || modeChanged || filterChanged)
            {
                _incoming.Cancel();
                foreach (var pane in Workspace.Panes) pane.Clear();
                Resume();
            }
        }
        if (_compact == compact && _inputOnly == inputOnly) return;
        bool returning = _inputOnly && !inputOnly;
        if (inputOnly)
        {
            _incoming.Cancel();
            ClearTranslations();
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
            _revision = -1;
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
        _chatLines.Clear();
        if (_room != 0 && Model.Draft.Length > 0) _drafts[_room] = Model.Draft;
        else _drafts.Remove(_room);
        if (room == 0) _drafts.Clear();
        while (_drafts.Count > 50) _drafts.Remove(_drafts.Keys.First());
        _room = room;
        _anchorId = anchorId;
        _live = false;
        EmojiPanel.ForgetSelection();
        _timeline = timeline;
        _timeline.SetVisibleEvents(_visibleEvents, _captainEntriesOnly);
        _timeline.SetRetainedEvents(_retained);
        _statisticsRevision = -1;
        StatisticsBar.Visibility = Visibility.Collapsed;
        StatisticsText.SetFields([]);
        StatisticsScroll.ScrollToTop();
        _pendingDraft = null;
        Model.Draft = _drafts.GetValueOrDefault(room, "");
        Model.Sending = false;
        _revision = -1;
        foreach (var pane in Workspace.Panes) pane.Clear();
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
        _filter = tab.Tag is FeedGroup group ? group : null;
        Workspace.SelectFilter(_filter != null || _compact, (_filter ?? FeedGroup.None) & FeedGroup.Tools);
        tab.BringIntoView();
        UpdateEmptyHint();
        foreach (var pane in Workspace.Panes) pane.Clear();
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
                if (_filter == previous.Id) AllTab.IsChecked = true;
                TabStrip.Children.Remove(_tabs[previous.Id]);
                _tabs.Remove(previous.Id);
            }
            foreach (var item in groups)
            {
                if (!_tabs.TryGetValue(item.Id, out var tab))
                {
                    tab = new MessageTab { Style = (Style)Resources["Tab"] };
                    RegisterTab(item.Id, tab);
                    tab.Unread = _counts[System.Numerics.BitOperations.TrailingZeroCount((uint)item.Id)];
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

    private void UpdateEmptyHint() => EmptyHint.Text = _available == FeedGroup.None
        ? "请在设置中开启直播事件" : _onlyUnread ? "暂无未读" : _live ? "等待新消息" : "主播未开播";

    private void UpdateCompactFilter(bool compact, bool inputOnly) =>
        ClearUnreadFilter.Visibility = compact && !inputOnly && _onlyUnread ? Visibility.Visible : Visibility.Collapsed;

    private void UpdateComposerVisibility(bool compact, bool inputOnly)
    {
        bool visible = inputOnly || _showComposer;
        if (!visible) ClosePicker();
        Composer.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        ExpandComposer.Visibility = !visible ? Visibility.Visible : Visibility.Collapsed;
    }

    private void SetComposer(bool show)
    {
        _showComposer = show;
        UpdateComposerVisibility(_compact, _inputOnly);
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
        if (!_canFilterUnread) return;
        _onlyUnread = !_onlyUnread;
        OnlyUnreadChanged?.Invoke(_onlyUnread);
        UpdateCompactFilter(_compact, _inputOnly);
        UpdateEmptyHint();
        _incoming.OnFilterChanged();
        foreach (var pane in Workspace.Panes) pane.Clear();
        Resume();
    }

    private void PinMessageClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: ChatLine line }) SetPin(line, !line.IsPinned);
    }

    private void SetPin(ChatLine line, bool pin)
    {
        if (!Model.ShowMessagePins) return;
        if (_timeline.SetPinned(line.Entry, pin)) line.NotifyPinChanged();
        else if (pin)
            PinFailed?.Invoke(line.Entry.IsInvalidated ? "这条消息已失效" :
                $"最多可置顶 {MessageTimeline.PinLimit} 条，请先取消一些置顶");
        RefreshPanes();
    }

    private TimelineEntry[] ReadEntries() => Model.ShowMessagePins ? _timeline.ReadWithPins() : _timeline.Read();

    private FeedGroup Route(ChatLine line) => line.Entry.Message.Category is { } kind
        ? _routes.GetValueOrDefault(kind) : FeedGroup.Interaction;

    internal void MarkCurrentRead() => MarkGroupRead(_filter ?? FeedGroup.Messages);

    private ChatLine LineFor(TimelineEntry entry)
    {
        var line = _chatLines.GetOrAdd(entry, static (item, anchorId) => new ChatLine(item, anchorId), _anchorId);
        line.ReadMode = entry.Message.Category is { } kind ? ModeFor(kind) : ReadMode.OnDisplay;
        line.InUnreadFilter = _onlyUnread;
        return line;
    }

    internal void MarkAllRead() => MarkGroupRead(FeedGroup.Messages);

    private void MarkGroupRead(FeedGroup groups)
    {
        // 只处理点击时的快照。不同栏、不同分类和之后到达的消息不受影响。
        List<ChatLine> pending = [];
        foreach (var entry in ReadEntries())
        {
            var line = LineFor(entry);
            if ((groups & Route(line)) == 0 || !line.IsUnread) continue;
            line.Seen = true;
            pending.Add(line);
        }
        _timeline.MarkRead(pending.Select(line => line.Entry));
        foreach (var line in pending) line.NotifyReadChanged();
        RefreshPanes();
    }

    private void MarkReadClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: ChatLine line }) ToggleRead(line);
    }

    private void ToggleRead(ChatLine line)
    {
        if (!line.CanMarkRead) return;
        line.Seen = !line.IsMarkedRead;
        _timeline.SetRead(line.Entry, !line.IsMarkedRead);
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
        _revision = -1;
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
        var revision = _timeline.StatisticsRevision;
        if (_statisticsRevision == revision) return;
        _statisticsRevision = revision;
        var stats = _timeline.ReadStatistics();
        Workspace.Ranking?.Display(_timeline.ReadRanking(), stats.ContainsKey(LiveEventKind.Rank), Model.ShowNickname);
        var fields = stats.OrderBy(pair => pair.Key)
            .Where(pair => pair.Key != LiveEventKind.Rank || Model.ShowNickname && Workspace.Ranking == null)
            .Select(pair => (pair.Key, $"{LiveEventOptions.Label(pair.Key)} {pair.Value}")).ToArray();
        StatisticsText.SetFields(fields);
        StatisticsBar.Visibility = StatisticsText.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    private LiveMessage? RefreshEntrance()
    {
        LiveMessage? latest = null;
        if (!Workspace.IsSplit && _live && !_inputOnly && !_onlyUnread && _filter == null)
        {
            // 只在使用单行预览的进场类型中取最近一条，手动已读的进场留在列表中。
            bool enter = UsesPreview(LiveEventKind.Enter);
            bool effect = UsesPreview(LiveEventKind.EntryEffect);
            bool guard = UsesPreview(LiveEventKind.GuardEntry);
            if (enter || effect || guard)
                latest = _timeline.RecentEntrance(EntranceLifetime, enter, effect, guard);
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
        bool anchor = ChatLine.IsFromAnchor(latest, _anchorId);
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
        var preview = RefreshEntrance();
        if (_inputOnly) return;
        RefreshStatistics();
        var revision = !Workspace.IsSplit && _filter == null &&
            ModeFor(LiveEventKind.Enter) == ReadMode.Silent && ModeFor(LiveEventKind.EntryEffect) == ReadMode.Silent &&
            ModeFor(LiveEventKind.GuardEntry) == ReadMode.Silent
            ? _timeline.NonEntranceRevision : _timeline.Revision;
        if (revision == _revision) return;
        _revision = revision;
        // 一次读取保证分类角标和各栏看到同一批消息。已读状态随记录走，切换布局不重置。
        var panes = Workspace.Panes;
        foreach (var pane in panes)
        {
            pane.Snapshot.Clear();
            pane.Pinned.Clear();
            pane.UnreadCount = 0;
        }
        Array.Clear(_counts);
        int total = 0, waiting = 0;
        bool displaying = !IsLoaded || IsVisible;
        bool pins = Model.ShowMessagePins;
        _timeline.CopyVisibleTo(_snapshot, pins);
        foreach (var entry in _snapshot)
        {
            var line = LineFor(entry);
            var group = line.Group;
            if ((_available & group) == 0) continue;
            var route = Route(line);
            if ((_filter.GetValueOrDefault(FeedGroup.Messages) & route) != 0)
            {
                // 同一条记录可进入多个分组。合并到同一栏时只追加一次，已读和置顶状态共用。
                bool previewOnly = !_onlyUnread && line.IsEntrance && !line.CanMarkRead && _filter == null && !Workspace.IsSplit;
                if (previewOnly && displaying && ReferenceEquals(preview, entry.Message)) line.Seen = true;
                bool queued = false;
                for (int i = 0; i < panes.Count; i++)
                {
                    var pane = panes[i];
                    if ((pane.Groups & route) == 0) continue;
                    if (pins && line.IsPinned) pane.Pinned.Add(line);
                    if (previewOnly || _onlyUnread && !line.IsUnread) continue;
                    pane.Snapshot.Add(line);
                    queued |= pane.IsWaiting(line);
                    if (!_onlyUnread && displaying && !pane.Paused) line.Seen = true;
                }
                if (queued) waiting++;
                if (line.IsUnread)
                    for (int i = 0; i < panes.Count; i++)
                        if ((panes[i].Groups & route) != 0) panes[i].UnreadCount++;
            }
            if (!line.IsUnread) continue;
            total++;
            for (uint bits = (uint)route; bits != 0; bits &= bits - 1)
                _counts[System.Numerics.BitOperations.TrailingZeroCount(bits)]++;
        }
        _snapshot.Clear();
        foreach (var (id, tab) in _tabs)
            tab.Unread = _counts[System.Numerics.BitOperations.TrailingZeroCount((uint)id)];
        AllTab.Unread = total;
        bool pending = panes.Any(pane => pane.UnreadCount > 0);
        bool action = pending || (_manual & (_filter ?? FeedGroup.Messages)) != 0;
        if (CanMarkCurrentRead != pending || HasReadAction != action)
        {
            CanMarkCurrentRead = pending;
            HasReadAction = action;
            ReadActionChanged?.Invoke();
        }
        Workspace.UpdateUnread(_manual);
        bool paused = panes.Any(pane => pane.Paused);
        if (Paused != paused)
        {
            Paused = paused;
            PauseChanged?.Invoke();
        }
        var recalled = paused ? _timeline.ReadRecalledIds() : null;
        Action<ChatLine>? translate = translateNew && _room > 0 && IsVisible ? _incoming.Enqueue : null;
        if (translate != null && panes.Count > 1 && (Workspace.AvailablePanels & FeedGroup.Custom) != 0)
        {
            var queued = new HashSet<ChatLine>();
            translate = line => { if (queued.Add(line)) _incoming.Enqueue(line); };
        }
        foreach (var pane in panes) pane.Update(recalled, translate, _onlyUnread);
        Jump.Content = waiting > 0 ? $"↓  {waiting} 条新消息" : "↓  回到最新";
        Jump.Visibility = paused ? Visibility.Visible : Visibility.Collapsed;
        EmptyHint.Visibility = !Workspace.IsSplit && Workspace.Captions == null && Workspace.Ranking == null && Feed.Items.Count == 0 && panes[0].Pinned.Count == 0
            ? Visibility.Visible : Visibility.Collapsed;
    }
}
