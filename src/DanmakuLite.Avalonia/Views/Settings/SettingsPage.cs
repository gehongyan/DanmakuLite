using Avalonia.Controls.Primitives;
using DanmakuLite.Desktop.Controls.Images;
using DanmakuLite.Desktop.Shell;
using DanmakuLite.ViewModels.Settings;

namespace DanmakuLite.Desktop.Views.Settings;

internal sealed class SettingsPage : UserControl
{
    private readonly DesktopShell _shell;
    private readonly Grid _columns = new();
    private readonly StackPanel _left = Ui.Stack(0);
    private readonly StackPanel _right = Ui.Stack(0);
    private readonly ScrollViewer _general;
    private readonly ScrollViewer _layout;
    private readonly ImageCacheViewModel? _imageCache;
    private readonly Control _about;
    private readonly Border _accountSlot = new();
    private TextBlock _presence = Ui.Text("", "subtle", true);
    private CaptionPreferences? _captions;
    private CheckBox? _onlyUnread;
    private StackPanel? _unread;
    private CheckBox? _pin;
    private CheckBox? _composer;
    private ToolbarEditor? _toolbar;
    private readonly Border _divider = new() { Margin = new Thickness(0, 10, 0, 14) };
    private bool _updating;
    private bool? _narrow;
    private AppSettings Settings => _shell.Settings;

    internal SettingsPage(DesktopShell shell)
    {
        _shell = shell;
        _imageCache = shell.Context.Demo ? null : new ImageCacheViewModel();
        _about = new AboutSection(shell).Build(_imageCache);
        Content = _columns;
        _general = Ui.Scroll(_left);
        _layout = Ui.Scroll(_right);
        _left.Margin = new Thickness(18, 10);
        _divider.Bind(Border.BackgroundProperty, _divider.GetResourceObservable("Line"));
        SizeChanged += (_, _) => ArrangeColumns(Bounds.Width < 680);
        ArrangeColumns(false);
    }

    internal void Open()
    {
        _left.Children.Clear();
        _captions = new CaptionPreferences(_shell);
        _left.Children.Add(_accountSlot);
        UpdateAccount();
        _pin = Toggle("窗口置顶", Settings.OnTop, value => Settings.OnTop = value);
        _left.Children.Add(new AppearancePreferences(_shell).Build(_pin));
        if (_narrow == true)
        {
            _left.Children.Add(_right);
        }
        _left.Children.Add(new HotKeyEditor(_shell).Build());
        _left.Children.Add(_captions.Build());
        _left.Children.Add(new TranslationPreferences(_shell).Build());
        _left.Children.Add(_about);
        _ = _imageCache?.RefreshAsync();
        Button reset = Ui.Button("恢复默认尺寸和位置", _shell.Window.ResetPlacement, "link");
        reset.Margin = new Thickness(-7, 0, 0, 0);
        reset.HorizontalAlignment = HorizontalAlignment.Left;
        _left.Children.Add(Fields.Rule(4, 4));
        WrapPanel actions = new();
        actions.Children.Add(reset);
        actions.Children.Add(Ui.Button("性能与诊断", _shell.Diagnostics.Open, "link"));
        _left.Children.Add(Ui.Row("*,Auto", actions, Ui.Button("退出浮幕", _shell.Window.Close)));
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
        if (narrow)
        {
            _layout.Content = null;
            _columns.ColumnDefinitions = new ColumnDefinitions("*");
            _right.Margin = new Thickness(0, 14, 0, 0);
            _left.Children.Insert(Math.Min(2, _left.Children.Count), _right);
        }
        else
        {
            _left.Children.Remove(_right);
            _columns.ColumnDefinitions = new ColumnDefinitions("*,1,*");
            _right.Margin = new Thickness(18, 12, 18, 14);
            _layout.Content = _right;
            Grid.SetColumn(_divider, 1);
            Grid.SetColumn(_layout, 2);
            _columns.Children.AddRange([_divider, _layout]);
        }
        _columns.Children.Add(_general);
    }

    internal void UpdateAccount()
    {
        Account? user = _shell.Context.Accounts.Current;
        bool demo = _shell.Context.Demo;
        string name = demo ? "离线演示" : user?.Name ?? "未登录";
        Portrait portrait = new(_shell.Context.Images, 40);
        portrait.Set(name, user?.Avatar);
        TextBlock nickname = Ui.Text(name, wrap: true);
        nickname.FontWeight = FontWeight.SemiBold;
        StackPanel identity = Ui.Stack(3, nickname, Ui.Text("哔哩哔哩", "subtle"));
        if (user != null)
        {
            ToolTip.SetTip(identity, $"UID  {user.UserId}");
        }
        Button login = Ui.Button(user == null ? "扫码登录" : "退出登录",
            () => _ = _shell.AccountActionAsync(), "link");
        login.IsVisible = !demo;
        Grid row = Ui.Row("Auto,*,Auto", portrait, identity, login);
        row.ColumnSpacing = 10;
        _accountSlot.Child = Ui.Stack(0, row, Fields.Rule(9));
    }

    internal void UpdateMode()
    {
        _right.Children.Clear();
        _presence = Ui.Text("", "subtle", true);
        SegmentPicker modes = new(["观众", "主播"], Settings.CurrentPreset == DisplayPreset.Streamer ? 1 : 0,
            _ => _shell.ChangeMode(), 30);
        Button reset = Ui.Button("重置当前模式", () => _ = ResetAsync(), "link");
        reset.Padding = new Thickness(3, 0);
        reset.FontSize = 12;
        Grid title = Ui.Row("*,Auto", Fields.Title("模式", 0, 0), reset);
        title.Margin = new Thickness(0, 0, 0, 5);
        CheckBox composer = Toggle("发送框", Settings.ShowComposer, value => Settings.ShowComposer = value);
        CheckBox pins = Toggle("消息置顶", Settings.ShowMessagePins, value => Settings.ShowMessagePins = value);
        _composer = composer;
        ToolTip.SetTip(composer, "控制普通窗口底部的发送框。迷你模式仍可输入，以下组件设置也会生效。");
        Disclosure input = new("弹幕输入", () => ComposerSettings(composer)) { Summary = "发送框、灯牌、表情等" };
        CheckBox presence = Toggle("以账号进入并保持在线", Settings.MaintainPresence,
            value => Settings.MaintainPresence = value);
        ToolTip.SetTip(presence, "登录后向正在直播的房间上报，隐藏窗口仍保持。其他人是否看到进场取决于 B 站。");
        _toolbar = new ToolbarEditor(_shell);
        _right.Children.AddRange([title, modes, LayoutChoices(), pins, presence, _presence, input,
            _toolbar.Section, Fields.Rule(), Fields.Title("消息与提醒", 12, 4)]);
        _right.Children.Add(new EventPreferences(_shell).Build());
        _onlyUnread = Toggle("仅看未读", Settings.OnlyUnread, value => Settings.OnlyUnread = value);
        ToolTip.SetTip(_onlyUnread, "只显示尚未处理的手动已读消息。即读和静默消息暂时隐藏，置顶区保留。");
        CheckBox important = Toggle("保留未读礼物、SC 和大航海", Settings.KeepImportantUnread,
            value => Settings.KeepImportantUnread = value);
        important.FontSize = 12;
        _unread = Ui.Stack(0, Fields.Rule(0, 4), _onlyUnread, important, Fields.Rule(4));
        _right.Children.Add(_unread);
        UpdateCommands();
        UpdatePresence();
    }

    private Control ComposerSettings(CheckBox composer)
    {
        UniformGrid grid = new() { Columns = 2, Margin = new Thickness(-12, 0, -12, 6) };
        grid.SizeChanged += (_, e) => grid.Columns = e.NewSize.Width < 334 ? 1 : 2;
        ComposerOptions options = Settings.Composer;
        grid.Children.AddRange([
            Item("粉丝灯牌", options.Medal, (o, value) => o with { Medal = value },
                "显示本房灯牌，允许切换时可点击选择。"),
            Item("实时计数", options.Counter, (o, value) => o with { Counter = value },
                "关闭计数后仍检查长度，超限时禁止发送。"),
            Item("草稿翻译", options.Translation, (o, value) => o with { Translation = value },
                "在左侧配置发送弹幕翻译后显示入口。"),
            Item("弹幕样式", options.Style, (o, value) => o with { Style = value }),
            Item("表情按钮", options.Emoji, (o, value) => o with { Emoji = value }),
            Item("点赞按钮", options.Like, (o, value) => o with { Like = value })
        ]);
        foreach (Control box in grid.Children)
        {
            box.Margin = new Thickness(12, 0);
        }
        return Ui.Stack(0, composer, grid);

        CheckBox Item(string label, bool value, Func<ComposerOptions, bool, ComposerOptions> change,
            string? hint = null)
        {
            CheckBox box = Toggle(label, value, next => Settings.Composer = change(Settings.Composer, next));
            if (hint != null)
            {
                ToolTip.SetTip(box, hint);
            }
            return box;
        }
    }

    private Control LayoutChoices()
    {
        ChatLayout layout = Settings.ChatLayout;
        int split = Math.Max(layout.Columns, 2);
        SegmentPicker choices = new(["单栏", "分栏"], layout.Columns == 1 ? 0 : 1,
            index => Select(index == 0 ? 1 : split), 28)
        { Width = 140 };
        Control[] options = layout.Workspace == null
            ? [Ui.Menu("两栏", () => Select(2)), Ui.Menu("三栏", () => Select(3))]
            : [Ui.Menu("恢复自动分栏", () => _ = RestoreColumnsAsync())];
        choices.ContextMenu = new ContextMenu { ItemsSource = options };
        choices.ContextMenu.Closed += (_, _) => choices.SetSelection(Settings.ChatLayout.Columns == 1 ? 0 : 1);
        ToolTip.SetTip(choices, layout.Workspace == null ? "右键可切换两栏或三栏" : "已保存自定义布局，右键可恢复自动分栏");
        Grid row = Fields.Line("消息布局", choices);
        row.Margin = new Thickness(0, 6, 0, 3);
        return row;

        void Select(int columns)
        {
            Settings.ChatLayout = Settings.ChatLayout with { Columns = columns };
            _shell.ApplySettings();
            if (columns > 1)
            {
                split = columns;
            }
        }
    }

    private async Task RestoreColumnsAsync()
    {
        ChatLayout layout = Settings.ChatLayout;
        if (await Sheet.Ask(_shell.Window, "恢复自动分栏",
            "将移除当前模式的面板位置、浮窗和独立工具。消息分组、订阅和其他设置保留。", "恢复")
            && !_shell.ClosingDown && layout == Settings.ChatLayout)
        {
            Settings.ChatLayout = layout with { Workspace = null };
            _shell.ApplySettings();
            UpdateMode();
        }
    }

    internal void UpdateCommands()
    {
        if (_onlyUnread == null || _unread == null || _pin == null || _composer == null)
        {
            return;
        }

        _updating = true;
        try
        {
            var subscriptions = _shell.Timeline.Feed.Subscriptions;
            _unread.IsVisible = subscriptions.CanFilterUnread;
            _onlyUnread.IsChecked = subscriptions.OnlyUnread;
            _composer.IsChecked = Settings.ShowComposer;
            _pin.IsChecked = Settings.OnTop;
            _toolbar?.Refresh();
        }
        finally
        {
            _updating = false;
        }
    }

    private CheckBox Toggle(string label, bool value, Action<bool> set) => Fields.Toggle(label, value, next =>
    {
        if (_updating)
        {
            return;
        }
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
