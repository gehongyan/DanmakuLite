using System.Collections.ObjectModel;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using DanmakuLite.Models;
using DanmakuLite.ViewModels;

namespace DanmakuLite.Views;

// 每栏独立滚动；回看礼物时，旁边的弹幕仍可跟随直播。
internal sealed class MessagePane
{
    private ObservableCollection<ChatLine> _lines = [];
    private readonly Action _pauseChanged;
    private ScrollViewer? _scroll;
    private bool _scrollPending;
    private bool _paused;
    private bool _jumpToEnd;
    private long _last;
    private readonly ChatViewModel _model;
    private readonly Style _pinnableRow;
    private PinnedStrip? _strip;
    private bool _showPins;

    internal DockPanel Content { get; } = new();
    internal List<ChatLine> Pinned { get; } = [];
    internal event Action<ChatLine>? UnpinRequested;
    internal event Action<ChatLine>? ReadRequested;
    public ListBox Feed { get; } = new();
    public List<ChatLine> Snapshot { get; } = [];
    public int UnreadCount { get; set; }
    public bool Paused
    {
        get => _paused;
        set
        {
            if (_paused && !value) _jumpToEnd = true;
            _paused = value;
        }
    }
    internal bool IsWaiting(ChatLine line) => Paused && line.Sequence > _last;
    public FeedGroup Groups { get; }

    public MessagePane(FeedGroup groups, ChatViewModel model, ChatTemplateSelector templates, Action pauseChanged)
    {
        Groups = groups;
        _pauseChanged = pauseChanged;
        _model = model;
        _pinnableRow = templates.PinnableRow;
        Content.Children.Add(Feed);
        Feed.DataContext = model;
        Feed.SetBinding(Control.FontSizeProperty, nameof(ChatViewModel.TextSize));
        Feed.ItemTemplateSelector = templates;
        Feed.ItemsSource = _lines;
        // 混排短弹幕和长 SC 时，小窗中预排屏外行可能反复重测。只复用视口内的行。
        VirtualizingPanel.SetCacheLength(Feed, new VirtualizationCacheLength(0));
        Feed.PreviewMouseWheel += FeedWheel;
        Feed.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler(FeedScrolled));
        Feed.AddHandler(ScrollBar.ScrollEvent, new ScrollEventHandler(ScrollBarMoved), true);
    }

    public void Clear()
    {
        Paused = false;
        _lines.Clear();
        Snapshot.Clear();
        Pinned.Clear();
        _strip?.Update(Pinned, _model);
        _last = 0;
    }

    private void UpdatePins()
    {
        if (_showPins != _model.ShowMessagePins)
        {
            _showPins = _model.ShowMessagePins;
            if (_showPins) Feed.ItemContainerStyle = _pinnableRow;
            else Feed.ClearValue(ItemsControl.ItemContainerStyleProperty);
        }
        if (_strip == null)
        {
            if (Pinned.Count == 0) return;
            _strip = new PinnedStrip();
            _strip.UnpinRequested += line => UnpinRequested?.Invoke(line);
            _strip.ReadRequested += line => ReadRequested?.Invoke(line);
            DockPanel.SetDock(_strip, Dock.Top);
            Content.Children.Insert(0, _strip);
            Content.SizeChanged += (_, e) => _strip.SetAvailableHeight(e.NewSize.Height);
            _strip.SetAvailableHeight(Content.ActualHeight);
        }
        Pinned.Sort(static (a, b) => b.Entry.PinOrder.CompareTo(a.Entry.PinOrder));
        _strip.Update(Pinned, _model);
    }

    public bool IsReading(ChatLine line)
    {
        if (Paused || !Feed.IsVisible || Feed.ActualHeight <= 0 ||
            Feed.ItemContainerGenerator.ContainerFromItem(line) is not ListBoxItem { IsVisible: true } row) return false;
        double top = row.TranslatePoint(default, Feed).Y;
        return top < Feed.ActualHeight && top + row.ActualHeight > 0;
    }

    public void Update(HashSet<string>? recalled, Action<ChatLine>? translate, bool onlyUnread)
    {
        UpdatePins();
        if (Paused)
        {
            // 仅看未读时，过期记录也要离开列表，确保可见的待处理项仍能一键已读。
            int visible = Snapshot.Count - 1;
            for (var i = _lines.Count - 1; i >= 0; i--)
            {
                var sequence = _lines[i].Sequence;
                if (onlyUnread)
                    while (visible >= 0 && Snapshot[visible].Sequence > sequence) visible--;
                if (onlyUnread && (visible < 0 || Snapshot[visible].Sequence != sequence) || _lines[i].Entry.IsInvalidated ||
                    _lines[i].Id is { } id && recalled?.Contains(id) == true)
                    _lines.RemoveAt(i);
            }
            return;
        }
        // 其他栏收到新消息时，当前栏不重复更新列表或滚动。
        if (!_jumpToEnd && _lines.Count == Snapshot.Count &&
            (_lines.Count == 0 || ReferenceEquals(_lines[^1], Snapshot[^1]))) return;
        _jumpToEnd = false;
        // 切换标签或重排时，直接挂载整份历史，避免逐条通知 WPF 创建和更新集合视图。
        if (Snapshot.Count >= 32 && (_lines.Count == 0 || _lines[^1].Sequence < Snapshot[0].Sequence))
        {
            _lines = new ObservableCollection<ChatLine>(Snapshot);
            Feed.ItemsSource = _lines;
            if (translate != null)
                foreach (var line in Snapshot)
                    if (line.Sequence > _last) translate(line);
            _last = Snapshot[^1].Sequence;
            QueueScroll();
            return;
        }
        if (_lines.Count > 0 && (Snapshot.Count == 0 || _lines[^1].Sequence < Snapshot[0].Sequence))
            _lines.Clear();
        // 两边按序号递增，一次倒序遍历即可剔除撤回和过期的消息。
        int index = Snapshot.Count - 1;
        for (var i = _lines.Count - 1; i >= 0; i--)
        {
            long sequence = _lines[i].Sequence;
            while (index >= 0 && Snapshot[index].Sequence > sequence) index--;
            if (index < 0 || Snapshot[index].Sequence != sequence) _lines.RemoveAt(i);
        }
        // 恢复未读时可能在历史中间补回一行，按原序插入，不重复翻译。
        for (int i = 0; i < Snapshot.Count; i++)
        {
            var line = Snapshot[i];
            if (i < _lines.Count && ReferenceEquals(_lines[i], line)) continue;
            _lines.Insert(i, line);
            if (line.Sequence > _last) translate?.Invoke(line);
        }
        _last = Snapshot.Count == 0 ? 0 : Snapshot[^1].Sequence;
        QueueScroll();
    }

    private void Pause(bool paused)
    {
        if (Paused == paused || !Feed.IsVisible) return;
        Paused = paused;
        _pauseChanged();
    }

    private void FeedWheel(object sender, MouseWheelEventArgs e)
    {
        if (_scroll is not { } scroll) return;
        if (e.Delta > 0 && scroll.ScrollableHeight > 0) Pause(true);
        else if (e.Delta < 0 && scroll.ScrollableHeight - scroll.VerticalOffset < 1) Pause(false);
    }

    private void FeedScrolled(object sender, ScrollChangedEventArgs e)
    {
        if (e.OriginalSource is not ScrollViewer scroller) return;
        _scroll = scroller;
        if (e.ExtentHeightChange != 0 || e.ViewportHeightChange != 0)
        {
            if (!Paused) QueueScroll();
            return;
        }
        if (e.VerticalChange > 0 && scroller.ScrollableHeight - scroller.VerticalOffset < 1) Pause(false);
    }

    private void ScrollBarMoved(object sender, ScrollEventArgs e)
    {
        if (e.OriginalSource is ScrollBar { Orientation: Orientation.Vertical } bar)
            Pause(e.NewValue < bar.Maximum - 1);
    }

    private void QueueScroll()
    {
        if (_scrollPending || !Feed.IsVisible || _lines.Count == 0) return;
        _scrollPending = true;
        Feed.Dispatcher.InvokeAsync(() =>
        {
            _scrollPending = false;
            if (Paused || !Feed.IsVisible || _lines.Count == 0) return;
            if (_scroll is null) Feed.ScrollIntoView(_lines[^1]);
            else _scroll.ScrollToEnd();
        }, DispatcherPriority.Loaded);
    }
}
