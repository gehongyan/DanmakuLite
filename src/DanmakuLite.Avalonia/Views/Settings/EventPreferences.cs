using Avalonia.Controls.Primitives;
using DanmakuLite.Desktop.Shell;

namespace DanmakuLite.Desktop.Views.Settings;

internal sealed class EventPreferences
{
    private static readonly LiveEventKind[] Events = Enum.GetValues<LiveEventKind>()
        .Where(kind => LiveEventOptions.IsConfigurable(kind) && !LiveEventOptions.IsStatistic(kind)).ToArray();
    private static readonly LiveEventKind[] Statistics = Enum.GetValues<LiveEventKind>()
        .Where(LiveEventOptions.IsStatistic).ToArray();
    private static readonly LiveEventKind[][] Groups = Events.GroupBy(LiveEventOptions.Group)
        .Select(group => group.ToArray()).ToArray();

    private readonly DesktopShell _shell;
    private readonly Disclosure _events;
    private readonly Disclosure _statistics;
    private readonly Button _reset;
    private readonly StackPanel _rows = Ui.Stack(0);
    private readonly UniformGrid _stats = new() { Columns = 2, Margin = new Thickness(-7, 0, -7, 5) };
    private AppSettings Settings => _shell.Settings;
    private int _group;

    internal EventPreferences(DesktopShell shell)
    {
        _shell = shell;
        _events = new Disclosure("直播事件", BuildEvents);
        _statistics = new Disclosure("直播间统计", BuildStatistics);
        _reset = Ui.Button("恢复推荐", Reset, "link");
        Update();
    }

    internal Control Build()
    {
        Disclosure display = new("消息显示", Display) { Summary = "时间戳、昵称、粉丝牌等" };
        return Ui.Stack(0, _events, Fields.Rule(), _statistics, Fields.Rule(), display);
    }

    private void Update()
    {
        int stats = Statistics.Count(Settings.IsEventVisible);
        _events.Summary = $"已开启 {Events.Count(Settings.IsEventVisible)} / {Events.Length} 项";
        _statistics.Summary = stats == 0 ? "关闭" : $"已开启 {stats} / {Statistics.Length} 项";
        _reset.IsEnabled = Settings.EventVisibility.Count > 0;
    }

    private Control BuildEvents()
    {
        SegmentPicker groups = new(Groups.Select(group => LiveEventOptions.Group(group[0])).ToArray(), 0,
            index =>
            {
                _rows.Children[_group].IsVisible = false;
                _group = index;
                _rows.Children[index].IsVisible = true;
            }, 24, 12);
        groups.WrapBelow(280, 2);
        groups.Margin = new Thickness(0, 0, 0, 5);
        for (int i = 0; i < Groups.Length; i++)
        {
            int group = i;
            Ui.AttachMenu(groups[i], () => Batch(Groups[group]));
        }
        FillRows();
        Grid reset = Ui.Row("*,Auto", Ui.Text("所有事件与统计", "subtle"), _reset);
        reset.Margin = new Thickness(0, 1, 0, 4);
        return Ui.Stack(0, groups, _rows, reset);
    }

    private void FillRows()
    {
        _rows.Children.Clear();
        for (int i = 0; i < Groups.Length; i++)
        {
            StackPanel group = Ui.Stack(0);
            group.IsVisible = _group == i;
            foreach (LiveEventKind kind in Groups[i])
            {
                group.Children.Add(new EventSettingRow(Settings, kind, Apply));
            }
            _rows.Children.Add(group);
        }
    }

    private Control BuildStatistics()
    {
        TextBlock help = Ui.Text("统计显示在弹幕窗顶部，无需开启账号在线。部分指标开启后会在进房时主动查询，后续按平台推送更新。",
            "subtle", true);
        _stats.SizeChanged += (_, e) => _stats.Columns = e.NewSize.Width < 294 ? 1 : 2;
        Ui.AttachMenu(_stats, () => Batch(Statistics));
        FillStatistics();
        return Ui.Stack(5, help, _stats);
    }

    private void FillStatistics()
    {
        _stats.Children.Clear();
        foreach (LiveEventKind kind in Statistics)
        {
            CheckBox box = Fields.Toggle(LiveEventOptions.Label(kind), Settings.IsEventVisible(kind), value =>
            {
                Settings.SetEventVisible(kind, value);
                Apply();
            });
            box.Margin = new Thickness(7, 0);
            box.FontSize = 12;
            _stats.Children.Add(box);
        }
    }

    private IEnumerable<Control> Batch(LiveEventKind[] events)
    {
        yield return Ui.Menu("全部开启", () => Change(true));
        yield return Ui.Menu("全部关闭", () => Change(false));
        yield return Ui.Menu("恢复默认", () => Change(null));

        void Change(bool? value)
        {
            foreach (LiveEventKind kind in events)
            {
                Settings.SetEventVisible(kind, value ?? LiveEventOptions.DefaultVisible(kind, Settings.CurrentPreset));
                if (value == null)
                {
                    Settings.SetReadMode(kind, null);
                }
            }
            Rebuild();
        }
    }

    private void Reset()
    {
        Settings.ResetEventVisibility();
        Rebuild();
    }

    private void Rebuild()
    {
        if (_rows.Children.Count > 0)
        {
            FillRows();
        }
        if (_stats.Children.Count > 0)
        {
            FillStatistics();
        }
        Apply();
    }

    private void Apply()
    {
        if (Settings.OnlyUnread && !Events.Any(kind =>
                Settings.IsEventVisible(kind) && Settings.GetReadMode(kind) == ReadMode.Manual))
        {
            Settings.OnlyUnread = false;
        }
        Update();
        _shell.ApplySettings();
    }

    private Control Display()
    {
        UniformGrid grid = new() { Columns = 2, Margin = new Thickness(-12, 0, -12, 6) };
        grid.SizeChanged += (_, e) => grid.Columns = e.NewSize.Width < 334 ? 1 : 2;
        CheckBox medals = Item("粉丝团牌子", Settings.ShowMedals, v => Settings.ShowMedals = v);
        CheckBox levels = Item("牌子等级", Settings.ShowMedalLevel, v => Settings.ShowMedalLevel = v);
        CheckBox guard = Item("大航海图标", Settings.ShowGuardIcon, v => Settings.ShowGuardIcon = v);
        levels.IsEnabled = guard.IsEnabled = Settings.ShowMedals;
        medals.IsCheckedChanged += (_, _) => levels.IsEnabled = guard.IsEnabled = Settings.ShowMedals;
        grid.Children.AddRange([
            Item("时间戳", Settings.ShowTime, v => Settings.ShowTime = v),
            Item("用户昵称", Settings.ShowNickname, v => Settings.ShowNickname = v),
            Item("消费等级", Settings.ShowWealthLevel, v => Settings.ShowWealthLevel = v),
            medals, levels, guard,
            Item("房管标记", Settings.ShowRoomAdmin, v => Settings.ShowRoomAdmin = v),
            Item("头衔标志", Settings.ShowUserTitle, v => Settings.ShowUserTitle = v),
            Item("特殊底纹", Settings.ShowChatBubble, v => Settings.ShowChatBubble = v),
            Item("礼物图标", Settings.ShowGiftIcon, v => Settings.ShowGiftIcon = v),
            Item("礼物数量", Settings.ShowGiftCount, v => Settings.ShowGiftCount = v),
            Item("礼物金额", Settings.ShowGiftPrice, v => Settings.ShowGiftPrice = v),
            Item("盲盒来源", Settings.ShowBlindBox, v => Settings.ShowBlindBox = v),
            Item("SC 标识", Settings.ShowSuperChatLabel, v => Settings.ShowSuperChatLabel = v),
            Item("SC 金额", Settings.ShowSuperChatPrice, v => Settings.ShowSuperChatPrice = v),
            Item("图片表情", Settings.ShowEmoticons, v => Settings.ShowEmoticons = v)
        ]);
        foreach (Control item in grid.Children)
        {
            item.Margin = new Thickness(12, 0);
        }
        return grid;

        CheckBox Item(string label, bool enabled, Action<bool> set) => Fields.Toggle(label, enabled, value =>
        {
            set(value);
            _shell.ApplySettings();
        });
    }
}
