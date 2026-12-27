using DanmakuLite.Models;
using DanmakuLite.Models.Settings;

namespace DanmakuLite.Views;

/// <summary>按类别组织直播事件的开关和阅读策略。</summary>
public partial class EventSettingsView
{
    private readonly Dictionary<LiveEventKind, CheckBox> _options = [];
    private readonly Dictionary<LiveEventKind, EventSettingRow> _rows = [];
    internal CheckBox CaptainOnly { get; } = new()
    {
        Content = "仅舰长（不含提督和总督）",
        FontSize = 12,
        Margin = new Thickness(16, 0, 0, 3),
        Height = 29,
        Visibility = Visibility.Collapsed,
        ToolTip = "只筛选大航海进场。要仅看舰长进场，请同时关闭普通进场和特殊进场。"
    };
    private AppSettings? _settings;

    internal event Action? Changed;

    /// <summary>创建当前模式的直播事件设置列表。</summary>
    public EventSettingsView()
    {
        InitializeComponent();
        foreach (IGrouping<string, LiveEventKind> group in Enum.GetValues<LiveEventKind>()
            .Where(LiveEventOptions.IsConfigurable).GroupBy(LiveEventOptions.Group))
        {
            StackPanel? section = LiveEventOptions.IsStatistic(group.First()) ? null : AddGroup(group.Key);
            foreach (LiveEventKind kind in group)
            {
                if (section != null)
                {
                    EventSettingRow row = new(kind, OptionHint(kind));
                    if (kind == LiveEventKind.GuardEntry)
                    {
                        row.Row.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                        Grid.SetRow(CaptainOnly, 2);
                        Grid.SetColumnSpan(CaptainOnly, 2);
                        row.Row.Children.Add(CaptainOnly);
                    }
                    row.ModeSelected += SelectReadMode;
                    section.Children.Add(row);
                    _rows.Add(kind, row);
                    _options.Add(kind, row.VisibilityToggle);
                    continue;
                }
                CheckBox box = new()
                {
                    Content = LiveEventOptions.Label(kind),
                    Tag = kind,
                    ToolTip = OptionHint(kind),
                    Margin = new Thickness(7, 0, 7, 0),
                    Height = 32,
                    FontSize = 12
                };
                StatisticsGrid.Children.Add(box);
                _options.Add(kind, box);
            }
        }
    }

    private string OptionHint(LiveEventKind kind)
    {
        string mode = _settings?.CurrentPreset ?? DisplayPreset.Viewer;
        bool recommended = LiveEventOptions.DefaultVisible(kind, mode);
        string recommendation = recommended ? "推荐开启" : "推荐关闭";
        if (LiveEventOptions.DependsOnMode(kind))
        {
            recommendation = _settings?.EventVisibility.ContainsKey(kind.ToString()) == true
                ? "已手动设置" : $"{mode}模式{recommendation}";
        }

        return kind switch
        {
            LiveEventKind.Recall => $"{recommendation}。关闭提示后仍会移除匹配的弹幕。",
            LiveEventKind.SuperChatRecall => $"{recommendation}。提示撤回的 SC，保留原始留言。",
            LiveEventKind.Chat => $"{recommendation}。普通观众的文字弹幕，包括夹有表情的文字。",
            LiveEventKind.EmoticonChat => $"{recommendation}。普通观众单独发送的表情包或纯表情组合。",
            LiveEventKind.GuardChat => $"{recommendation}。舰长、提督和总督的文字弹幕，包括夹有表情的文字。",
            LiveEventKind.GuardEmoticonChat => $"{recommendation}。舰长、提督和总督单独发送的表情包或纯表情组合。",
            LiveEventKind.Share => $"{recommendation}。显示观众分享直播间的消息。",
            LiveEventKind.Enter => $"{recommendation}。观众进房的普通通知，在「进场」中逐条显示。",
            LiveEventKind.GuardEntry => $"{recommendation}。大航海成员的特效进场，包括舰长、提督和总督。",
            LiveEventKind.EntryEffect => $"{recommendation}。除大航海进场以外的特效进场，显示为「欢迎」。",
            LiveEventKind.Like => $"{recommendation}。「互动」中逐条显示点赞，点赞总数可在「直播间统计」中开启。",
            LiveEventKind.Online => $"{recommendation}。显示平台推送的在线榜人数，可能有上限。",
            LiveEventKind.Watched => $"{recommendation}。显示直播间累计看过人数。",
            LiveEventKind.HighEnergy => $"{recommendation}。显示高能用户人数。",
            LiveEventKind.Rank => $"{recommendation}。统计栏显示榜首，分栏时可从加号添加高能榜名单。",
            _ => recommendation
        };
    }

    private StackPanel AddGroup(string title)
    {
        RadioButton selector = new()
        { Content = title };
        StackPanel section = new()
        { Visibility = Visibility.Collapsed };
        EventSections.Children.Add(section);
        EventGroups.Children.Add(selector);
        selector.Checked += (_, _) => section.Visibility = Visibility.Visible;
        selector.Unchecked += (_, _) => section.Visibility = Visibility.Collapsed;
        selector.IsChecked = EventGroups.Children.Count == 1;
        return section;
    }

    private void LayoutChanged(object sender, SizeChangedEventArgs e)
    {
        if (!e.WidthChanged)
        {
            return;
        }

        bool narrow = e.NewSize.Width < 280;
        EventGroups.Columns = narrow ? 2 : 4;
        StatisticsGrid.Columns = narrow ? 1 : 2;
        foreach (EventSettingRow row in _rows.Values)
        {
            row.SetNarrow(narrow);
        }
    }

    internal void Open(AppSettings settings)
    {
        _settings = settings;
        CaptainOnly.IsChecked = settings.CaptainEntriesOnly;
        foreach ((LiveEventKind kind, CheckBox? box) in _options)
        {
            box.IsChecked = settings.IsEventVisible(kind);
            box.ToolTip = OptionHint(kind);
        }
        ResetEvents.Content = "恢复推荐";
        ResetEvents.ToolTip = "恢复事件与统计显示，保留已读方式。";
        foreach (EventSettingRow row in _rows.Values)
        {
            row.ShowReadMode(settings);
        }

        UpdateSummary();
    }

    private void SelectReadMode(LiveEventKind kind, ReadMode? mode)
    {
        if (_settings == null)
        {
            return;
        }

        _settings.SetReadMode(kind, mode);
        _rows[kind].ShowReadMode(_settings);
        Changed?.Invoke();
    }

    private void OptionClick(object sender, RoutedEventArgs e)
    {
        if (_settings == null || e.OriginalSource is not CheckBox box)
        {
            return;
        }

        if (box == CaptainOnly)
        {
            _settings.CaptainEntriesOnly = box.IsChecked == true;
        }
        else if (box.Tag is LiveEventKind kind)
        {
            _settings.SetEventVisible(kind, box.IsChecked == true);
            box.ToolTip = OptionHint(kind);
        }
        else
        {
            return;
        }

        UpdateSummary();
        Changed?.Invoke();
    }

    private void ResetClick(object sender, RoutedEventArgs e)
    {
        if (_settings == null)
        {
            return;
        }

        _settings.ResetEventVisibility();
        Open(_settings);
        Changed?.Invoke();
    }

    private void UpdateSummary()
    {
        int stats = StatisticsGrid.Children.OfType<CheckBox>().Count(box => box.IsChecked == true);
        int events = _options.Values.Count(box => box.IsChecked == true) - stats;
        EventDisplayToggle.Tag = $"已开启 {events} / {_options.Count - StatisticsGrid.Children.Count} 项";
        StatisticsToggle.Tag = stats == 0 ? "关闭" : $"已开启 {stats} / {StatisticsGrid.Children.Count} 项";
        CaptainOnly.Visibility = _options[LiveEventKind.GuardEntry].IsChecked == true
            ? Visibility.Visible
            : Visibility.Collapsed;
        ResetEvents.IsEnabled = _settings?.EventVisibility.Count > 0 || _settings?.CaptainEntriesOnly == true;
    }
}
