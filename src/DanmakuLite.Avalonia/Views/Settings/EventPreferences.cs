using Avalonia.Controls.Primitives;
using DanmakuLite.Desktop.Shell;

namespace DanmakuLite.Desktop.Views.Settings;

internal sealed class EventPreferences(DesktopShell shell)
{
    private static readonly LiveEventKind[][] Groups = Enum.GetValues<LiveEventKind>()
        .Where(LiveEventOptions.IsConfigurable)
        .GroupBy(LiveEventOptions.Group)
        .Select(group => group.ToArray()).ToArray();

    private AppSettings Settings => shell.Settings;

    internal Control Build()
    {
        StackPanel body = Ui.Stack(2);
        foreach (LiveEventKind[] events in Groups)
        {
            bool statistics = LiveEventOptions.IsStatistic(events[0]);
            string title = LiveEventOptions.Group(events[0]);
            Disclosure? section = null;
            section = new Disclosure(title, () => BuildRows(events, statistics, () => Update(section!, events)));
            Update(section, events);
            body.Children.Add(section);
        }
        return Fields.Section("直播事件", body);
    }

    private void Update(Disclosure section, LiveEventKind[] events) =>
        section.Summary = $"{events.Count(Settings.IsEventVisible)} / {events.Length}";

    private Control BuildRows(LiveEventKind[] events, bool stats, Action update)
    {
        StackPanel editor = Ui.Stack(4);
        void Rebuild()
        {
            editor.Children.Clear();
            foreach (LiveEventKind kind in events)
            {
                editor.Children.Add(BuildRow(kind, update));
            }
            update();
        }

        void ChangeAll(bool? value)
        {
            foreach (LiveEventKind kind in events)
            {
                Settings.SetEventVisible(kind, value ?? LiveEventOptions.DefaultVisible(kind, Settings.CurrentPreset));
                if (value == null)
                {
                    Settings.SetReadMode(kind, null);
                    if (kind == LiveEventKind.GuardEntry)
                    {
                        Settings.CaptainEntriesOnly = false;
                    }
                }
            }
            Apply();
            Rebuild();
        }

        Rebuild();
        Button enable = Ui.Button("全部开启", () => ChangeAll(true), "link");
        Button disable = Ui.Button("全部关闭", () => ChangeAll(false), "link");
        Button restore = Ui.Button("恢复默认", () => ChangeAll(null), "link");
        StackPanel body = Ui.Stack(4, Ui.Inline(3, enable, disable, restore), editor);
        if (!stats)
        {
            body.Children.Add(Ui.Text("即读会在显示时清除未读，手动需点击已读。", "subtle", true));
        }
        body.Margin = new Thickness(3, 0, 3, 9);
        return body;
    }

    private Control BuildRow(LiveEventKind kind, Action update)
    {
        bool visible = Settings.IsEventVisible(kind);
        Button? read = null;
        CheckBox? captain = null;
        CheckBox box = Fields.Toggle(LiveEventOptions.Label(kind), visible, enabled =>
        {
            Settings.SetEventVisible(kind, enabled);
            if (read != null)
            {
                read.IsVisible = enabled;
            }
            if (captain != null)
            {
                captain.IsVisible = enabled;
            }
            Apply();
            update();
        });

        if (!LiveEventOptions.HasReadMode(kind))
        {
            return box;
        }

        read = Ui.Button(Mode(Settings.GetReadMode(kind)), () => Ui.OpenMenu(read!, Modes(kind, read!), true), "soft");
        read.MinWidth = 62;
        read.IsVisible = visible;
        Grid line = Ui.Row("*,Auto", box, read);
        if (kind != LiveEventKind.GuardEntry)
        {
            return line;
        }

        captain = Fields.Toggle("只显示舰长进场", Settings.CaptainEntriesOnly, value =>
        {
            Settings.CaptainEntriesOnly = value;
            Apply();
        });
        captain.IsVisible = visible;
        captain.Margin = new Thickness(25, 1, 0, 3);
        return Ui.Stack(2, line, captain);
    }

    private IEnumerable<Control> Modes(LiveEventKind kind, Button button)
    {
        void SetMode(ReadMode? mode)
        {
            Settings.SetReadMode(kind, mode);
            button.Content = Mode(Settings.GetReadMode(kind));
            Apply();
        }
        foreach (ReadMode mode in Enum.GetValues<ReadMode>())
        {
            yield return Ui.Menu(Mode(mode), () => SetMode(mode),
                Settings.GetReadMode(kind) == mode ? "\uE73E" : null);
        }
        yield return new Separator();
        yield return Ui.Menu($"恢复默认 · {Mode(Settings.DefaultReadMode(kind))}", () => SetMode(null));
    }

    private static string Mode(ReadMode mode) => mode switch
    {
        ReadMode.Silent => "静默",
        ReadMode.OnDisplay => "即读",
        ReadMode.Manual => "手动",
        _ => throw new ArgumentOutOfRangeException(nameof(mode))
    };

    private void Apply()
    {
        if (Settings.OnlyUnread && !Enum.GetValues<LiveEventKind>().Any(kind =>
                Settings.IsEventVisible(kind) && Settings.GetReadMode(kind) == ReadMode.Manual))
        {
            Settings.OnlyUnread = false;
        }
        shell.ApplySettings();
    }

    internal Control Display()
    {
        UniformGrid grid = new() { Columns = 2 };
        CheckBox medals = Item("粉丝灯牌", Settings.ShowMedals, v => Settings.ShowMedals = v);
        CheckBox levels = Item("灯牌等级", Settings.ShowMedalLevel, v => Settings.ShowMedalLevel = v);
        CheckBox guard = Item("大航海图标", Settings.ShowGuardIcon, v => Settings.ShowGuardIcon = v);
        levels.IsEnabled = guard.IsEnabled = Settings.ShowMedals;
        medals.IsCheckedChanged += (_, _) => levels.IsEnabled = guard.IsEnabled = Settings.ShowMedals;
        grid.Children.AddRange([
            Item("时间戳", Settings.ShowTime, v => Settings.ShowTime = v),
            Item("用户昵称", Settings.ShowNickname, v => Settings.ShowNickname = v),
            Item("消费等级", Settings.ShowWealthLevel, v => Settings.ShowWealthLevel = v),
            medals, levels, guard,
            Item("图片表情", Settings.ShowEmoticons, v => Settings.ShowEmoticons = v),
            Item("礼物图标", Settings.ShowGiftIcon, v => Settings.ShowGiftIcon = v),
            Item("礼物数量", Settings.ShowGiftCount, v => Settings.ShowGiftCount = v),
            Item("礼物金额", Settings.ShowGiftPrice, v => Settings.ShowGiftPrice = v),
            Item("盲盒来源", Settings.ShowBlindBox, v => Settings.ShowBlindBox = v),
            Item("SC 标识", Settings.ShowSuperChatLabel, v => Settings.ShowSuperChatLabel = v),
            Item("SC 金额", Settings.ShowSuperChatPrice, v => Settings.ShowSuperChatPrice = v)
        ]);
        return grid;

        CheckBox Item(string label, bool enabled, Action<bool> set) => Fields.Toggle(label, enabled, value =>
        {
            set(value);
            shell.ApplySettings();
        });
    }
}
