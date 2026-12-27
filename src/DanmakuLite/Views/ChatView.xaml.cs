using System.Collections.ObjectModel;
using System.Runtime.CompilerServices;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using DanmakuLite.Controls;
using DanmakuLite.Models;
using DanmakuLite.Translation;
using DanmakuLite.ViewModels;

namespace DanmakuLite.Views;

public partial class ChatView : UserControl
{
    private static readonly TimeSpan EntranceLifetime = TimeSpan.FromSeconds(5);
    private readonly ObservableCollection<ChatLine> _lines = [];
    // 同一条时间线记录在各标签间复用。弱键让被时间线淘汰的消息和译文一起释放。
    private readonly ConditionalWeakTable<TimelineEntry, ChatLine> _chatLines = new();
    private readonly IncomingChatTranslation _incoming = new();
    private readonly DispatcherTimer _clock = new() { Interval = TimeSpan.FromMilliseconds(120) };
    private readonly Dictionary<long, string> _drafts = [];
    private ChatViewModel Model => (ChatViewModel)DataContext;
    private MessageTimeline _timeline = new();
    private HashSet<LiveEventKind> _visibleEvents = Enum.GetValues<LiveEventKind>().Where(LiveEventOptions.DefaultVisible).ToHashSet();
    private long _statisticsRevision = -1;
    private MessageKind? _filter;
    private long _room;
    private long _anchorId;
    private (bool Anchor, int Wealth) _entryBadges;
    private long _revision = -1;
    private long _last;
    private bool _paused;
    private long? _readingEntranceGroup;
    private bool _compact;
    private bool _inputOnly;
    private bool _canSend;
    private bool _loggedIn;
    private bool _live;
    private string? _pendingDraft;
    private Func<string, CancellationToken, Task<string>>? _translateDraft;
    private CancellationTokenSource? _draftRequest;
    private bool _draftUsesGoogle;
    private bool _scrollPending;
    private ScrollViewer? _scroll;

    public event Action<LiveEmoticon?>? SendRequested;
    public event Action? RetryRequested;
    internal event Action<string>? IncomingTranslationFailed;
    internal event Action? LoginRequested;
    public string Draft => Model.Draft;
    public bool Sending => Model.Sending;

    // 按开启的选项预留，避免每条进场提示出现、消失都改变窗口尺寸。
    internal double ExtraRowsHeight =>
        (_visibleEvents.Any(LiveEventOptions.IsStatistic) ? 26 : 0) +
        (_visibleEvents.Contains(LiveEventKind.Enter) || _visibleEvents.Contains(LiveEventKind.EntryEffect) ? 30 : 0);

    public ChatView()
    {
        InitializeComponent();
        Feed.ItemTemplateSelector = new ChatTemplateSelector(Resources);
        Feed.ItemsSource = _lines;
        Feed.AddHandler(ScrollBar.ScrollEvent, new ScrollEventHandler(ScrollBarMoved), true);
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
            if (_clock.IsEnabled) Refresh();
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

    private bool IsReading(ChatLine line)
    {
        if (_room == 0 || _inputOnly || _paused || !Feed.IsVisible || Feed.ActualHeight <= 0 ||
            Feed.ItemContainerGenerator.ContainerFromItem(line) is not ListBoxItem { IsVisible: true } row) return false;
        double top = row.TranslatePoint(default, Feed).Y;
        return top < Feed.ActualHeight && top + row.ActualHeight > 0;
    }

    internal void Configure(AppSettings settings, bool compact, bool inputOnly = false)
    {
        Model.ShowTime = settings.ShowTime;
        if (Model.ShowNickname != settings.ShowNickname || Model.ShowWealthLevel != settings.ShowWealthLevel)
        {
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
        var visible = Enum.GetValues<LiveEventKind>().Where(settings.IsEventVisible).ToHashSet();
        if (!_visibleEvents.SetEquals(visible))
        {
            bool updateFeed = Enum.GetValues<LiveEventKind>().Any(kind =>
                !LiveEventOptions.IsStatistic(kind) && visible.Contains(kind) != _visibleEvents.Contains(kind));
            _visibleEvents = visible;
            _timeline.SetVisibleEvents(visible);
            RefreshStatistics();
            if (updateFeed)
            {
                _incoming.Cancel();
                _lines.Clear();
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
        Tabs.Visibility = compact || inputOnly ? Visibility.Collapsed : Visibility.Visible;
        Messages.Visibility = EmojiButton.Visibility = inputOnly ? Visibility.Collapsed : Visibility.Visible;
        Composer.Margin = inputOnly ? new Thickness(21, 8, 8, 8) :
            compact ? new Thickness(9, 4, 10, 8) : new Thickness(13, 8, 14, 12);
        Feed.Margin = compact ? new Thickness(8, 2, 5, 1) : new Thickness(12, 4, 8, 0);
        EntryBar.Margin = compact ? new Thickness(9, 1, 10, 0) : new Thickness(13, 2, 14, 0);
        UpdateAlert();
        _clock.IsEnabled = IsVisible && !inputOnly;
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
        _timeline.SetVisibleEvents(_visibleEvents);
        _statisticsRevision = -1;
        StatisticsBar.Visibility = Visibility.Collapsed;
        StatisticsText.Text = "";
        StatisticsScroll.ScrollToLeftEnd();
        _pendingDraft = null;
        Model.Draft = _drafts.GetValueOrDefault(room, "");
        Model.Sending = false;
        _paused = false;
        _readingEntranceGroup = null;
        _last = 0;
        _revision = -1;
        _lines.Clear();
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
        EmptyHint.Text = live ? "等待新消息" : "主播未开播";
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

    private void FilterChanged(object sender, RoutedEventArgs e)
    {
        if (!IsInitialized || e.OriginalSource is not RadioButton tab) return;
        _incoming.OnFilterChanged();
        _filter = Enum.TryParse<MessageKind>(tab.Tag?.ToString(), out var kind) ? kind : null;
        _lines.Clear();
        Resume();
    }

    private void PauseClick(object sender, RoutedEventArgs e)
    {
        if (_paused) Resume();
        else SetPaused();
    }

    private void EntryToggleClick(object sender, RoutedEventArgs e)
    {
        if (sender is not ToggleButton { DataContext: ChatLine line } button) return;
        if (button.IsChecked != true)
        {
            if (_readingEntranceGroup == line.EntranceGroupId)
            {
                _readingEntranceGroup = null;
                if (_paused) Resume();
            }
            return;
        }
        if (!_paused) _readingEntranceGroup = line.EntranceGroupId;
        if (ItemsControl.ContainerFromElement(Feed, button) is not ListBoxItem row) return;
        row.UpdateLayout();
        if (!PauseForLongGroup(row)) row.BringIntoView();
    }

    private bool PauseForLongGroup(ListBoxItem row)
    {
        // 已展开的组也可能随着更多人进房而长到一屏以上。停在组首，避免名单跳到最后。
        if (!Feed.IsVisible || row.ActualHeight <= Feed.ActualHeight) return false;
        if (!_paused) SetPaused(readingGroup: true);
        row.BringIntoView(new Rect(0, 0, row.ActualWidth, Feed.ActualHeight));
        return true;
    }

    private void ResumeClick(object sender, RoutedEventArgs e) => Resume();

    private void Resume()
    {
        _readingEntranceGroup = null;
        _paused = false;
        _revision = -1;
        Refresh();
    }

    private void SetPaused(bool readingGroup = false)
    {
        if (!readingGroup) _readingEntranceGroup = null;
        _incoming.Cancel();
        _paused = true;
        _revision = -1;
        Refresh();
    }

    private void FeedWheel(object sender, MouseWheelEventArgs e)
    {
        if (e.Delta > 0 && !_paused && _scroll is { ScrollableHeight: > 0 }) SetPaused();
        else if (e.Delta < 0 && _paused && _scroll is { } s && s.ScrollableHeight - s.VerticalOffset < 1) Resume();
    }

    private void FeedScrolled(object sender, ScrollChangedEventArgs e)
    {
        if (_inputOnly || e.OriginalSource is not ScrollViewer scroller) return;
        _scroll = scroller;
        if (e.ExtentHeightChange != 0 || e.ViewportHeightChange != 0)
        {
            if (!_paused) QueueScroll();
            return;
        }
        if (e.VerticalChange > 0 && _paused && scroller.ScrollableHeight - scroller.VerticalOffset < 1) Resume();
    }

    private void ScrollBarMoved(object sender, ScrollEventArgs e)
    {
        // Restoring the message panel also moves the viewport. Only pause for user input.
        if (_inputOnly || e.OriginalSource is not ScrollBar { Orientation: Orientation.Vertical } bar) return;
        if (!_paused && e.NewValue < bar.Maximum - 1) SetPaused();
        else if (_paused && e.NewValue >= bar.Maximum - 1) Resume();
    }

    private void QueueScroll()
    {
        if (_inputOnly || _scrollPending || !IsVisible || _lines.Count == 0) return;
        _scrollPending = true;
        Dispatcher.InvokeAsync(() =>
        {
            _scrollPending = false;
            if (_inputOnly || _paused || !IsVisible || _lines.Count == 0) return;
            if (_readingEntranceGroup == _lines[^1].EntranceGroupId &&
                Feed.ItemContainerGenerator.ContainerFromIndex(_lines.Count - 1) is ListBoxItem row &&
                PauseForLongGroup(row)) return;
            if (_scroll is null) Feed.ScrollIntoView(_lines[^1]);
            else _scroll.ScrollToEnd();
        }, DispatcherPriority.Loaded);
    }

    private void StatisticsWheel(object sender, MouseWheelEventArgs e)
    {
        if (StatisticsScroll.ScrollableWidth <= 0) return;
        StatisticsScroll.ScrollToHorizontalOffset(StatisticsScroll.HorizontalOffset - Math.Sign(e.Delta) * 90);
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
        var fields = stats.OrderBy(pair => pair.Key)
            .Where(pair => pair.Key != LiveEventKind.Rank || Model.ShowNickname)
            .Select(pair => $"{LiveEventOptions.Label(pair.Key)} {pair.Value}");
        StatisticsText.Text = string.Join(_compact ? "  ·  " : "    ·    ", fields);
        StatisticsBar.Visibility = StatisticsText.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    private void RefreshEntrance()
    {
        var latest = _live && !_inputOnly && _filter == null &&
            (_visibleEvents.Contains(LiveEventKind.Enter) || _visibleEvents.Contains(LiveEventKind.EntryEffect))
            ? _timeline.RecentEntrance(EntranceLifetime) : null;
        if (latest == null)
        {
            if (EntryBar.Visibility != Visibility.Collapsed)
            {
                EntryBar.Visibility = Visibility.Collapsed;
                EntryName.Text = EntryAction.Text = "";
                EntryBadges.Children.Clear();
                _entryBadges = default;
            }
            return;
        }
        var name = Model.ShowNickname && !string.IsNullOrWhiteSpace(latest.Nickname) ? latest.Nickname : "";
        bool anchor = ChatLine.IsFromAnchor(latest, _anchorId);
        int wealth = Model.ShowWealthLevel && !latest.IsAnonymous ? latest.WealthLevel : 0;
        bool unnamed = name.Length == 0 && !anchor;
        // 紧凑窗口优先保留昵称，避免两枚标记和完整进场文案把名字挤成省略号。
        var action = _compact && (anchor || wealth > 0)
            ? unnamed ? "有观众进场" : "进场"
            : unnamed ? "有观众进入了直播间" : "进入了直播间";
        if (_entryBadges != (anchor, wealth))
        {
            _entryBadges = (anchor, wealth);
            EntryBadges.Children.Clear();
            if (anchor) EntryBadges.Children.Add(MessageBadge.Anchor());
            if (wealth > 0) EntryBadges.Children.Add(MessageBadge.Wealth(wealth));
        }
        else if (EntryBar.Visibility == Visibility.Visible && EntryName.Text == name && EntryAction.Text == action) return;
        EntryName.Text = name;
        EntryAction.Text = action;
        EntryBar.Visibility = Visibility.Visible;
    }

    internal void Refresh(bool translateNew = false)
    {
        // 单行提示按收到时间过期，即使消息列表没有更新也要检查。
        RefreshEntrance();
        if (_inputOnly) return;
        RefreshStatistics();
        bool includeEntrances = _filter == MessageKind.Interaction;
        var revision = includeEntrances ? _timeline.Revision : _timeline.NonEntranceRevision;
        if (revision == _revision) return;
        _revision = revision;
        var snapshot = _timeline.Read(_filter, includeEntrances);
        if (_paused)
        {
            var recalled = _timeline.ReadRecalledIds();
            for (var i = _lines.Count - 1; i >= 0; i--)
                if (_lines[i].Id is { } id && recalled.Contains(id)) _lines.RemoveAt(i);
        }
        else
        {
            // 同一组追加进场时会更新消息序号，按组首的稳定编号保留展开状态。
            var expanded = includeEntrances
                ? _lines.Where(line => line.IsExpanded).Select(line => line.EntranceGroupId).ToHashSet() : null;
            if (_lines.Count > 0 && (snapshot.Length == 0 || _lines[^1].Sequence < snapshot[0].Sequence))
                _lines.Clear();
            // 两边都按递增序号排列。一次倒序合并即可剔除撤回、合并和过期的消息。
            int index = snapshot.Length - 1;
            for (var i = _lines.Count - 1; i >= 0; i--)
            {
                long sequence = _lines[i].Sequence;
                while (index >= 0 && snapshot[index].Sequence > sequence) index--;
                if (index < 0 || snapshot[index].Sequence != sequence) _lines.RemoveAt(i);
            }
            long tail = _lines.Count == 0 ? 0 : _lines[^1].Sequence;
            foreach (var entry in snapshot)
            {
                if (entry.Sequence <= tail) continue;
                var line = entry.Message.Kind == MessageKind.Chat
                    ? _chatLines.GetOrAdd(entry, static (item, anchorId) => new ChatLine(item, anchorId), _anchorId)
                    : new ChatLine(entry, _anchorId);
                if (line.IsEntranceGroup && expanded?.Contains(line.EntranceGroupId) == true) line.IsExpanded = true;
                _lines.Add(line);
                if (translateNew && _room > 0 && IsVisible) _incoming.Enqueue(line);
            }
            _last = snapshot.LastOrDefault()?.Sequence ?? 0;
            QueueScroll();
        }
        int unread = _paused ? snapshot.Count(m => m.Sequence > _last) : 0;
        Jump.Content = unread > 0 ? $"↓  {unread} 条新消息" : "↓  回到最新";
        Jump.Visibility = _paused ? Visibility.Visible : Visibility.Collapsed;
        Pause.Content = _paused ? "\uE768" : "\uE769";
        Pause.ToolTip = _paused ? "继续滚动" : "暂停滚动";
        EmptyHint.Visibility = _lines.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }
}
