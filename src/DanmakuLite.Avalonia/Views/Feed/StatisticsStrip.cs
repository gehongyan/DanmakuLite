using Avalonia.Automation;
using Avalonia.Interactivity;
using DanmakuLite.Desktop.Views.Tools;
using DanmakuLite.Desktop.Views.Workspace;

namespace DanmakuLite.Desktop.Views.Feed;

internal sealed class StatisticsStrip : UserControl
{
    private const int RowHeight = 18;
    private const int ReservedHeight = 35 + 56 + 30 + 42 + 36 + 8;
    private readonly WrapPanel _items = new() { Background = Brushes.Transparent };
    private readonly ScrollViewer _scroll;
    private readonly Dictionary<LiveEventKind, TextBlock> _labels = [];
    private readonly ChatWorkspace _workspace;
    private readonly RoomTools _tools;
    private long _revision = -1;

    static StatisticsStrip()
    {
        PaddingProperty.OverrideDefaultValue<StatisticsStrip>(new Thickness(12, 4));
        MinHeightProperty.OverrideDefaultValue<StatisticsStrip>(RowHeight + 8);
    }

    internal StatisticsStrip(ChatWorkspace workspace, RoomTools tools)
    {
        _workspace = workspace;
        _tools = tools;
        _scroll = Ui.Scroll(_items);
        _scroll.Focusable = false;
        _scroll.AddHandler(PointerWheelChangedEvent, ScrollRow, RoutingStrategies.Tunnel);
        Bind(BackgroundProperty, this.GetResourceObservable("AccentPanel"));
        Content = _scroll;
        Resize(0);
        IsVisible = false;
    }

    internal void Resize(double available)
    {
        // 仅取外层分给弹幕页的高度，行数不参与窗口最小尺寸的计算。
        double rows = Math.Clamp(Math.Floor((available - ReservedHeight) / RowHeight), 1, 3);
        _scroll.MaxHeight = rows * RowHeight;
    }

    private void ScrollRow(object? sender, PointerWheelEventArgs e)
    {
        if (_scroll.Extent.Height > _scroll.Viewport.Height && e.Delta.Y != 0)
        {
            _scroll.Offset = new Vector(0, _scroll.Offset.Y - Math.Sign(e.Delta.Y) * RowHeight);
            e.Handled = true;
        }
    }

    internal void Reset()
    {
        Invalidate();
        _items.Children.Clear();
        _scroll.Offset = default;
        IsVisible = false;
    }

    internal void Invalidate() => _revision = -1;

    internal void Update(FeedController feed)
    {
        long revision = feed.Timeline.StatisticsRevision;
        if (revision == _revision)
        {
            return;
        }

        _revision = revision;
        Dictionary<LiveEventKind, string> stats = feed.Timeline.ReadStatistics();
        bool separate = (_workspace.Tools & FeedGroup.Rank) != 0;
        if (separate)
        {
            _tools.UpdateRank(feed.Timeline, stats.ContainsKey(LiveEventKind.Rank));
        }

        int index = 0;
        foreach ((LiveEventKind kind, string value) in stats.OrderBy(item => item.Key))
        {
            bool rank = kind == LiveEventKind.Rank;
            if (rank && (!feed.Model.ShowNickname || separate))
            {
                continue;
            }
            if (!_labels.TryGetValue(kind, out TextBlock? label))
            {
                _labels[kind] = label = Ui.Text("", "subtle", wrap: rank);
                label.Margin = new Thickness(0, 0, 12, 0);
                label.MinHeight = RowHeight;
                if (rank)
                {
                    Ui.AttachMenu(label, () => _workspace.Menu(FeedGroup.Rank));
                }
            }
            if (_items.Children.Count <= index || _items.Children[index] != label)
            {
                _items.Children.Remove(label);
                _items.Children.Insert(index, label);
            }
            string text = $"{LiveEventOptions.Label(kind)} {value}";
            if (label.Text != text)
            {
                label.Text = text;
                ToolTip.SetTip(label, text);
            }
            index++;
        }
        while (_items.Children.Count > index)
        {
            _items.Children.RemoveAt(_items.Children.Count - 1);
        }
        IsVisible = index != 0;
        string fields = string.Join("  ·  ", _items.Children.Cast<TextBlock>().Select(label => label.Text));
        AutomationProperties.SetName(this, IsVisible ? $"直播间统计，{fields}" : "直播间统计");
    }
}
