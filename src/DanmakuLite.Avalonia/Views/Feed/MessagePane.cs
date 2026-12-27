using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Interactivity;
using DanmakuLite.Desktop.Controls.Virtualization;
using DanmakuLite.ViewModels.Messages;

namespace DanmakuLite.Desktop.Views.Feed;

internal sealed class MessagePane : UserControl
{
    private readonly FeedPanel _panel = new();
    private readonly ListBox _list;
    private readonly TextBlock _empty = Ui.Text("等待新消息", "subtle");
    private readonly ListBox _pinned;
    private readonly Button _resume;
    private readonly Action _pauseChanged;
    private readonly bool _manual;
    private readonly Button _count;
    private readonly Button _read;
    private ChatLine[] _pins = [];
    private int _lastCount = -1;
    private bool _scrolling;

    internal PaneFeed Feed { get; }
    internal FeedGroup Groups => Feed.Groups;
    internal ListBox Messages => _list;
    internal FeedPanel Viewport => _panel;
    internal bool Paused => Feed.Paused;

    internal MessagePane(FeedGroup groups, Control? heading, bool manual, RowHost rows,
        Action pauseChanged, Action<FeedGroup> mark)
    {
        _pauseChanged = pauseChanged;
        _manual = manual;
        Feed = new PaneFeed(groups);
        _list = new ListBox
        {
            ItemsSource = Feed.Items,
            ItemsPanel = new FuncTemplate<Panel?>(() => _panel),
            ItemTemplate = new FuncDataTemplate<ChatLine>((_, _) => new MessageRow(rows), supportsRecycling: true),
            AutoScrollToSelectedItem = false,
            Margin = new Thickness(4, 1, 4, 1)
        };
        ScrollViewer.SetVerticalScrollBarVisibility(_list, ScrollBarVisibility.Hidden);
        _list.AddHandler(PointerWheelChangedEvent, ScrollWheel, RoutingStrategies.Tunnel);
        _list.AddHandler(ScrollViewer.ScrollChangedEvent, Scrolled);
        _list.AddHandler(KeyDownEvent, KeyScroll, RoutingStrategies.Tunnel);
        _pinned = new ListBox
        {
            IsVisible = false,
            ItemTemplate = new FuncDataTemplate<ChatLine>((_, _) => new PinnedItem(rows), supportsRecycling: true),
            AutoScrollToSelectedItem = false,
            MaxHeight = 92,
            Margin = new Thickness(6, 2)
        };
        _empty.HorizontalAlignment = HorizontalAlignment.Center;
        _empty.IsHitTestVisible = false;
        _resume = Ui.Button("↓ 回到最新", () => SetPaused(false), "primary");
        _resume.HorizontalAlignment = HorizontalAlignment.Center;
        _resume.VerticalAlignment = VerticalAlignment.Bottom;
        _resume.Margin = new Thickness(0, 0, 0, 6);
        _resume.IsVisible = false;
        _read = Ui.Button("一键已读", () => mark(Groups), "link");
        _read.FontSize = 12;
        _read.Padding = new Thickness(5, 2);
        _count = Ui.Button("", () => mark(Groups), "pill");
        _count.IsVisible = _read.IsVisible = false;
        Ui.Hint(_count, "将此面板全部标为已读");
        Panel stream = new() { Children = { _list, _empty, _resume } };
        if (heading == null)
        {
            Content = Ui.Rows("Auto,*", _pinned, stream);
        }
        else
        {
            Grid head = Ui.Row("*,Auto,Auto", heading, _count, _read);
            head.ColumnSpacing = 4;
            head.Margin = new Thickness(7, 2, 5, 3);
            Content = Ui.Rows("Auto,Auto,*", head, _pinned, stream);
        }
    }

    internal bool IsReading(ChatLine line) =>
        IsEffectivelyVisible && _panel.GetVisibleItems().Any(control => ReferenceEquals(control.DataContext, line));

    internal void SetPaused(bool value, bool notify = true)
    {
        if (value == Paused)
        {
            return;
        }
        Feed.Paused = value;
        _resume.IsVisible = value;
        if (!value)
        {
            _panel.Follow();
        }
        if (notify)
        {
            _pauseChanged();
        }
    }

    internal void Refresh(HashSet<string>? recalled, Action<ChatLine>? translate, bool onlyUnread, bool live)
    {
        bool follow = Feed.Synchronize(recalled, translate, onlyUnread);
        if (!ReferenceEquals(_list.ItemsSource, Feed.Items))
        {
            _list.ItemsSource = Feed.Items;
        }
        if (follow && !Paused)
        {
            _panel.Follow();
        }

        RefreshPins();
        if (_lastCount != Feed.UnreadCount)
        {
            _lastCount = Feed.UnreadCount;
            _read.IsVisible = _manual && _lastCount > 0;
            _count.IsVisible = _lastCount > 0;
            _count.Content = _manual ? $"待处理 {_lastCount}" : $"未读 {_lastCount}";
        }
        if (Paused)
        {
            int count = Feed.Snapshot.Count(Feed.IsWaiting);
            _resume.Content = count > 0 ? $"↓  {count} 条新消息" : "↓  回到最新";
        }
        _empty.IsVisible = Feed.Items.Count == 0 && _pins.Length == 0;
        if (_empty.IsVisible)
        {
            _empty.Text = Groups == FeedGroup.None ? "请在设置中开启直播事件" :
                onlyUnread ? "暂无未读" : live ? "等待新消息" : "主播未开播";
        }
    }

    private void RefreshPins()
    {
        if (Feed.Pinned.Count == 0 && _pins.Length == 0)
        {
            return;
        }
        Feed.Pinned.Sort(static (a, b) => b.Entry.PinOrder.CompareTo(a.Entry.PinOrder));
        if (_pins.SequenceEqual(Feed.Pinned))
        {
            return;
        }
        _pins = [.. Feed.Pinned];
        _pinned.ItemsSource = _pins;
        _pinned.IsVisible = _pins.Length > 0;
    }

    private void ScrollWheel(object? sender, PointerWheelEventArgs e)
    {
        if (e.Delta.Y > 0 && _panel.Extent.Height > _panel.Viewport.Height)
        {
            SetPaused(true);
        }
        else if (e.Delta.Y < 0 && AtEnd())
        {
            SetPaused(false);
        }
    }

    private bool AtEnd() => _panel.Extent.Height - _panel.Offset.Y - _panel.Viewport.Height < 1;

    private void KeyScroll(object? sender, KeyEventArgs e)
    {
        if (e.Key is Key.Up or Key.PageUp or Key.Home)
        {
            SetPaused(true);
        }
        else if (e.Key == Key.End)
        {
            SetPaused(false);
        }
    }

    private void Scrolled(object? sender, ScrollChangedEventArgs e)
    {
        if (_scrolling || e.ExtentDelta.Y != 0 || e.ViewportDelta.Y != 0)
        {
            return;
        }
        if (e.OffsetDelta.Y < 0 && !AtEnd() || e.OffsetDelta.Y > 0 && AtEnd())
        {
            _scrolling = true;
            try
            {
                SetPaused(!AtEnd());
            }
            finally
            {
                _scrolling = false;
            }
        }
    }
}
