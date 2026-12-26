using System.Windows.Controls.Primitives;
using DanmakuLite.Models;

namespace DanmakuLite.Views;

public partial class EventSettingsView : UserControl
{
    private readonly Dictionary<LiveEventKind, CheckBox> _options = [];
    private AppSettings? _settings;

    internal event Action? Changed;

    public EventSettingsView()
    {
        InitializeComponent();
        foreach (var group in Enum.GetValues<LiveEventKind>().GroupBy(LiveEventOptions.Group))
        {
            var grid = LiveEventOptions.IsStatistic(group.First()) ? StatisticsGrid : AddGroup(group.Key);
            foreach (var kind in group)
            {
                var box = new CheckBox
                {
                    Content = LiveEventOptions.Label(kind), Tag = kind, ToolTip = OptionHint(kind),
                    Margin = new Thickness(7, 0, 7, 0), Height = 32, FontSize = 12
                };
                grid.Children.Add(box);
                _options.Add(kind, box);
            }
        }
    }

    private static string OptionHint(LiveEventKind kind)
    {
        string recommendation = LiveEventOptions.DefaultVisible(kind) ? "推荐开启" : "推荐关闭";
        return kind switch
        {
            LiveEventKind.Recall or LiveEventKind.SuperChatRecall => $"{recommendation}。关闭提示后仍会移除匹配的消息。",
            LiveEventKind.Enter or LiveEventKind.EntryEffect =>
                $"{recommendation}。「全部」在输入框上方短暂显示最新进场，「互动」中可展开查看名单。",
            LiveEventKind.Like => $"{recommendation}。短时间内的点赞会合并为一条。",
            LiveEventKind.Online => $"{recommendation}。显示平台推送的在线榜人数，可能有上限。",
            LiveEventKind.Watched => $"{recommendation}。显示直播间累计看过人数。",
            LiveEventKind.HighEnergy => $"{recommendation}。显示高能用户人数。",
            LiveEventKind.Rank => $"{recommendation}。显示高能榜第一名。",
            _ => recommendation
        };
    }

    private UniformGrid AddGroup(string title)
    {
        var selector = new RadioButton { Content = title };
        var grid = new UniformGrid { Columns = 2, Visibility = Visibility.Collapsed };
        EventSections.Children.Add(grid);
        EventGroups.Children.Add(selector);
        selector.Checked += (_, _) => grid.Visibility = Visibility.Visible;
        selector.Unchecked += (_, _) => grid.Visibility = Visibility.Collapsed;
        selector.IsChecked = EventGroups.Children.Count == 1;
        return grid;
    }

    private void LayoutChanged(object sender, SizeChangedEventArgs e)
    {
        if (!e.WidthChanged) return;
        var narrow = e.NewSize.Width < 270;
        EventGroups.Columns = narrow ? 2 : 4;
        StatisticsGrid.Columns = narrow ? 1 : 2;
        foreach (UniformGrid grid in EventSections.Children) grid.Columns = StatisticsGrid.Columns;
    }

    internal void Open(AppSettings settings)
    {
        _settings = settings;
        foreach (var (kind, box) in _options) box.IsChecked = settings.IsEventVisible(kind);
        UpdateSummary();
    }

    private void OptionClick(object sender, RoutedEventArgs e)
    {
        if (_settings == null || e.OriginalSource is not CheckBox { Tag: LiveEventKind kind } box) return;
        _settings.SetEventVisible(kind, box.IsChecked == true);
        UpdateSummary();
        Changed?.Invoke();
    }

    private void ResetClick(object sender, RoutedEventArgs e)
    {
        if (_settings == null) return;
        _settings.ResetEventVisibility();
        Open(_settings);
        Changed?.Invoke();
    }

    private void UpdateSummary()
    {
        var stats = StatisticsGrid.Children.OfType<CheckBox>().Count(box => box.IsChecked == true);
        var events = _options.Values.Count(box => box.IsChecked == true) - stats;
        EventDisplayToggle.Tag = $"已开启 {events} / {_options.Count - StatisticsGrid.Children.Count} 项";
        StatisticsToggle.Tag = stats == 0 ? "关闭" : $"已开启 {stats} / {StatisticsGrid.Children.Count} 项";
        ResetEvents.IsEnabled = _options.Any(pair => pair.Value.IsChecked != LiveEventOptions.DefaultVisible(pair.Key));
    }
}
