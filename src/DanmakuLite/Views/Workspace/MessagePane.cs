using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using DanmakuLite.Controls;
using DanmakuLite.Models.Layout;
using DanmakuLite.ViewModels;
using DanmakuLite.ViewModels.Messages;
using DanmakuLite.Views.Messages;

namespace DanmakuLite.Views.Workspace;

// 将单栏的数据变化应用到虚拟化列表。每栏保留独立的滚动位置。
internal sealed class MessagePane
{
    private readonly Action _pauseChanged;
    private ScrollViewer? _scroll;
    private MessageStackPanel? _panel;
    private bool _scrollPending;
    private readonly ChatViewModel _model;
    private readonly Style _pinnableRow;
    private PinnedStrip? _strip;
    private bool _showPins;

    internal DockPanel Content { get; } = new();
    internal PaneFeed Messages { get; }
    internal List<ChatLine> Pinned => Messages.Pinned;
    internal event Action<ChatLine>? UnpinRequested;
    internal event Action<ChatLine>? ReadRequested;
    public ListBox Feed { get; }
    public int UnreadCount { get => Messages.UnreadCount; set => Messages.UnreadCount = value; }
    public FeedGroup Groups => Messages.Groups;

    public bool Paused
    {
        get => Messages.Paused;
        set
        {
            if (value)
            {
                StopScrolling();
            }
            Messages.Paused = value;
        }
    }

    public MessagePane(FeedGroup groups, ChatViewModel model, ChatTemplateSelector templates, Action pauseChanged)
    {
        Messages = new PaneFeed(groups);
        Feed = new MessageListBox(Messages);
        _pauseChanged = pauseChanged;
        _model = model;
        _pinnableRow = templates.PinnableRow;
        Content.Children.Add(Feed);
        Feed.DataContext = model;
        Feed.SetBinding(Control.FontSizeProperty, nameof(ChatViewModel.TextSize));
        Feed.ItemTemplateSelector = templates;
        Feed.ItemsSource = Messages.Items;
        Feed.PreviewMouseWheel += FeedWheel;
        Feed.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler(FeedScrolled));
        Feed.AddHandler(ScrollBar.ScrollEvent, new ScrollEventHandler(ScrollBarMoved), true);
    }

    public void Clear()
    {
        StopScrolling();
        Messages.Clear();
        _strip?.Update(Pinned, _model);
    }

    private void UpdatePins()
    {
        if (_showPins != _model.ShowMessagePins)
        {
            _showPins = _model.ShowMessagePins;
            if (_showPins)
            {
                Feed.ItemContainerStyle = _pinnableRow;
            }
            else
            {
                Feed.ClearValue(ItemsControl.ItemContainerStyleProperty);
            }
        }
        if (_strip == null)
        {
            if (Pinned.Count == 0)
            {
                return;
            }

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
        if (Paused || !Feed.IsVisible || Feed.ActualHeight <= 0
            || Feed.ItemContainerGenerator.ContainerFromItem(line) is not ListBoxItem { IsVisible: true } row)
        {
            return false;
        }

        double top = row.TranslatePoint(default, Feed).Y;
        return top < Feed.ActualHeight && top + row.ActualHeight > 0;
    }

    internal void StopScrolling() => _panel?.StopScrolling();

    private MessageStackPanel? FindPanel() =>
        _scroll?.Content is ItemsPresenter presenter
        && VisualTreeHelper.GetChildrenCount(presenter) == 1
        && VisualTreeHelper.GetChild(presenter, 0) is MessageStackPanel { IsItemsHost: true } panel
        && ReferenceEquals(panel.ScrollOwner, _scroll) ? panel : null;

    public void Update(HashSet<string>? recalled, Action<ChatLine>? translate, bool onlyUnread, bool animate)
    {
        UpdatePins();
        ChatLine? previous = animate ? Messages.FollowingTail : null;
        // 回看时更新未读数不能打断滚轮。回到底边若有积压消息，则立即追到最新。
        if (previous == null && !Paused && !KeepWheelPosition())
        {
            StopScrolling();
        }
        if (!Messages.Synchronize(recalled, translate, onlyUnread))
        {
            return;
        }

        if (!ReferenceEquals(Feed.ItemsSource, Messages.Items))
        {
            Feed.ItemsSource = Messages.Items;
        }

        // 先把本次排版的目标设为末尾，避免先排旧视口再排新视口，两次通知辅助功能。
        if (Feed.IsVisible && Messages.Items.Count > 0 && FindPanel() is { } panel)
        {
            _panel = panel;
            panel.FollowTail(Feed, previous);
            return;
        }

        StopScrolling();
        _panel = null;
        QueueScroll();
    }

    private bool KeepWheelPosition() =>
        _panel?.IsWheelScrolling == true && Messages.Items.Count != 0 && Messages.Snapshot.Count != 0
        && ReferenceEquals(Messages.Items[^1], Messages.Snapshot[^1]);

    private void Pause(bool paused)
    {
        if (Paused == paused || !Feed.IsVisible)
        {
            return;
        }

        Paused = paused;
        _pauseChanged();
    }

    private void FeedWheel(object sender, MouseWheelEventArgs e)
    {
        if (_scroll is not { } scroll)
        {
            return;
        }

        if (e.Delta > 0 && scroll.ScrollableHeight > 0)
        {
            Pause(true);
        }
        else if (e.Delta < 0 && scroll.ScrollableHeight - scroll.VerticalOffset < 1)
        {
            Pause(false);
        }
    }

    private void FeedScrolled(object sender, ScrollChangedEventArgs e)
    {
        if (e.OriginalSource is not ScrollViewer scroller)
        {
            return;
        }

        if (_scroll != scroller)
        {
            _scroll = scroller;
            _panel = FindPanel();
        }
        if (e.ExtentHeightChange != 0 || e.ViewportHeightChange != 0)
        {
            // 换行和卡片更新也可能缩短列表，使旧偏移量超过最新的底边。
            if (!Paused && Math.Abs(scroller.ScrollableHeight - scroller.VerticalOffset) >= 1)
            {
                QueueScroll();
            }

            return;
        }
        if (e.VerticalChange > 0 && scroller.ScrollableHeight - scroller.VerticalOffset < 1)
        {
            Pause(false);
        }
    }

    private void ScrollBarMoved(object sender, ScrollEventArgs e)
    {
        if (e.OriginalSource is ScrollBar { Orientation: Orientation.Vertical } bar)
        {
            StopScrolling();
            Pause(e.NewValue < bar.Maximum - 1);
        }
    }

    private void QueueScroll()
    {
        if (_scrollPending || !Feed.IsVisible || Messages.Items.Count == 0)
        {
            return;
        }

        _scrollPending = true;
        Feed.Dispatcher.InvokeAsync(() =>
        {
            _scrollPending = false;
            if (Paused || !Feed.IsVisible || Messages.Items.Count == 0)
            {
                return;
            }

            if (_scroll is null)
            {
                Feed.ScrollIntoView(Messages.Items[^1]);
            }
            else
            {
                _scroll.ScrollToBottom();
            }
        }, DispatcherPriority.Loaded);
    }
}
