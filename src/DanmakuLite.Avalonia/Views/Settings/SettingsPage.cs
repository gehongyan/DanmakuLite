using DanmakuLite.Desktop.Controls.Images;
using DanmakuLite.Desktop.Shell;

namespace DanmakuLite.Desktop.Views.Settings;

internal sealed class SettingsPage : UserControl
{
    private readonly DesktopShell _shell;
    private readonly Grid _columns = new();
    private readonly StackPanel _left = Ui.Stack(10);
    private readonly StackPanel _right = Ui.Stack(10);
    private readonly ScrollViewer _general;
    private readonly ScrollViewer _layout;
    private readonly Border _accountSlot = new();
    private TextBlock _presence = Ui.Text("", "subtle", true);
    private CaptionPreferences? _captions;
    private CheckBox? _onlyUnread;
    private bool? _narrow;
    private AppSettings Settings => _shell.Settings;

    internal SettingsPage(DesktopShell shell)
    {
        _shell = shell;
        Content = _columns;
        _general = Ui.Scroll(_left);
        _layout = Ui.Scroll(_right);
        _general.Padding = new Thickness(12, 5, 10, 14);
        _layout.Padding = new Thickness(3, 5, 12, 14);
        SizeChanged += (_, _) => ArrangeColumns(Bounds.Width < 712);
        ArrangeColumns(false);
    }

    internal void Open()
    {
        _left.Children.Clear();
        _captions = new CaptionPreferences(_shell);
        _left.Children.Add(_accountSlot);
        UpdateAccount();
        _left.Children.Add(new AppearancePreferences(_shell).Build());
        _left.Children.Add(new HotKeyEditor(_shell).Build());
        _left.Children.Add(_captions.Build());
        _left.Children.Add(new TranslationPreferences(_shell).Build());
        _left.Children.Add(new AboutSection(_shell).Build());
        _left.Children.Add(Ui.Button("恢复默认尺寸和位置", _shell.Window.ResetPlacement, "link"));
        UpdateSpeech();
        UpdateMode();
        _general.ScrollToHome();
        _layout.ScrollToHome();
    }

    private void ArrangeColumns(bool narrow)
    {
        if (_narrow == narrow)
        {
            return;
        }

        _narrow = narrow;
        _columns.Children.Clear();
        if (_general.Content is StackPanel group && group != _left)
        {
            group.Children.Clear();
        }
        _general.Content = _layout.Content = null;
        if (narrow)
        {
            _columns.ColumnDefinitions = new ColumnDefinitions("*");
            _general.Content = Ui.Stack(10, _left, _right);
        }
        else
        {
            _columns.ColumnDefinitions = new ColumnDefinitions("1*,1.1*");
            _general.Content = _left;
            _layout.Content = _right;
            Grid.SetColumn(_layout, 1);
            _columns.Children.Add(_layout);
        }
        _columns.Children.Add(_general);
    }

    internal void UpdateAccount()
    {
        Account? user = _shell.Context.Accounts.Current;
        bool demo = _shell.Context.Demo;
        string name = demo ? "离线演示" : user?.Name ?? "未登录";
        Portrait portrait = new(_shell.Context.Images, 38);
        portrait.Set(name, user?.Avatar);
        StackPanel identity = Ui.Stack(2, Ui.Text(name, "section"),
            Ui.Text(demo ? "仅使用本地模拟数据" : user == null ? "扫码后查看关注的直播间" : $"UID  {user.UserId}", "subtle"));
        Button login = Ui.Button(user == null ? "扫码登录" : "退出登录",
            () => _ = _shell.AccountActionAsync(), "link");
        login.IsVisible = !demo;
        Grid row = Ui.Row("Auto,*,Auto", portrait, identity, login);
        row.ColumnSpacing = 9;
        _accountSlot.Child = Ui.Card(row);
    }

    internal void UpdateMode()
    {
        _right.Children.Clear();
        _presence = Ui.Text("", "subtle", true);
        Grid modes = Fields.Options(["观众", "主播"], Settings.CurrentPreset == DisplayPreset.Streamer ? 1 : 0,
            _ => _shell.ChangeMode());
        Button reset = Ui.Button("重置当前模式", () => _ = ResetAsync(), "link");
        Grid columns = Fields.Options(["单栏", "两栏", "三栏"], Settings.ChatLayout.Columns - 1, index =>
        {
            Settings.ChatLayout = Settings.ChatLayout with { Columns = index + 1 };
            _shell.ApplySettings();
        });
        _right.Children.Add(Fields.Section("模式与布局", modes, columns,
            Toggle("底部显示发送框", Settings.ShowComposer, value => Settings.ShowComposer = value),
            Toggle("允许置顶消息", Settings.ShowMessagePins, value => Settings.ShowMessagePins = value),
            Toggle("以账号进入并保持在线", Settings.MaintainPresence, value => Settings.MaintainPresence = value),
            _presence, reset));
        _onlyUnread = Toggle("仅看未读", Settings.OnlyUnread, value => Settings.OnlyUnread = value);
        EventPreferences events = new(_shell);
        _right.Children.Add(Fields.Section("消息提醒", _onlyUnread,
            Toggle("保留重要未读", Settings.KeepImportantUnread, value => Settings.KeepImportantUnread = value),
            new Disclosure("消息显示", events.Display)));
        _right.Children.Add(Fields.Section("工具栏", new Disclosure("快捷按钮", new ToolbarEditor(_shell).Build)));
        _right.Children.Add(events.Build());
        UpdateFilters();
        UpdatePresence();
    }

    internal void UpdateFilters()
    {
        if (_onlyUnread != null)
        {
            _onlyUnread.IsEnabled = _shell.Timeline.Feed.Subscriptions.Manual != FeedGroup.None;
            _onlyUnread.IsChecked = Settings.OnlyUnread;
        }
    }

    private CheckBox Toggle(string label, bool value, Action<bool> set) => Fields.Toggle(label, value, next =>
    {
        set(next);
        _shell.ApplySettings();
    });

    private async Task ResetAsync()
    {
        string name = Settings.CurrentPreset;
        if (await Sheet.Ask(_shell.Window, $"重置{name}模式",
            "恢复此模式的默认布局、快捷按钮、消息显示、进房和订阅设置。窗口外观和账号保留。", "重置")
            && !_shell.ClosingDown && name == Settings.CurrentPreset)
        {
            Settings.ResetPreset();
            _shell.ApplySettings();
            UpdateMode();
        }
    }

    internal void UpdatePresence()
    {
        _presence.Text = _shell.Presence;
        _presence.IsVisible = !_shell.Context.Demo && Settings.MaintainPresence && _shell.Presence.Length > 0;
    }

    internal void UpdateSpeech() => _captions?.Update();
}
