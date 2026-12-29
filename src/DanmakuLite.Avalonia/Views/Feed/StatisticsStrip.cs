using DanmakuLite.Desktop.Views.Tools;
using DanmakuLite.Desktop.Views.Workspace;

namespace DanmakuLite.Desktop.Views.Feed;

internal sealed class StatisticsStrip : UserControl
{
    private readonly StackPanel _items = Ui.Inline(8);
    private readonly List<(LiveEventKind Kind, string Text)> _details = [];
    private readonly Dictionary<LiveEventKind, TextBlock> _labels = [];
    private readonly ChatWorkspace _workspace;
    private readonly RoomTools _tools;
    private long _revision = -1;

    static StatisticsStrip()
    {
        MarginProperty.OverrideDefaultValue<StatisticsStrip>(new Thickness(10, 0, 8, 2));
        MinHeightProperty.OverrideDefaultValue<StatisticsStrip>(22);
    }

    internal StatisticsStrip(ChatWorkspace workspace, RoomTools tools)
    {
        _workspace = workspace;
        _tools = tools;
        Content = new OverflowStrip(_items, "全部直播间统计", Menu);
        IsVisible = false;
        Ui.AttachMenu(this, () => workspace.Menu(FeedGroup.Rank));
    }

    private IEnumerable<Control> Menu()
    {
        foreach ((LiveEventKind kind, string text) in _details)
        {
            yield return new MenuItem { Header = text, IsEnabled = false };
            if (kind == LiveEventKind.Rank)
            {
                foreach (Control command in _workspace.Menu(FeedGroup.Rank))
                {
                    yield return command;
                }
            }
        }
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
        _details.Clear();
        foreach ((LiveEventKind kind, string text) in stats.OrderBy(item => item.Key))
        {
            if (kind != LiveEventKind.Rank || feed.Model.ShowNickname && !separate)
            {
                _details.Add((kind, $"{LiveEventOptions.Label(kind)} {text}"));
            }
        }

        for (int i = 0; i < _details.Count; i++)
        {
            (LiveEventKind kind, string text) = _details[i];
            if (!_labels.TryGetValue(kind, out TextBlock? label))
            {
                _labels[kind] = label = Ui.Text("", "subtle");
                label.Classes.Set("mint", kind == LiveEventKind.Rank);
            }
            if (i >= _items.Children.Count || _items.Children[i] != label)
            {
                _items.Children.Remove(label);
                _items.Children.Insert(i, label);
            }
            if (label.Text != text)
            {
                label.Text = text;
                ToolTip.SetTip(label, text);
            }
        }
        while (_items.Children.Count > _details.Count)
        {
            _items.Children.RemoveAt(_items.Children.Count - 1);
        }
        IsVisible = _details.Count != 0;
    }
}
