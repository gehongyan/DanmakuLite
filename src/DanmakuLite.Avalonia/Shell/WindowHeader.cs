using DanmakuLite.Desktop.Controls.Images;

namespace DanmakuLite.Desktop.Shell;

internal sealed class WindowHeader : UserControl
{
    private readonly DesktopShell _shell;
    private readonly WindowCommands _commands;
    private readonly Button _back;
    private readonly Button _avatar;
    private readonly Portrait _portrait;
    private readonly TextBlock _title = Ui.Text("浮幕", "title");
    private readonly TextBlock _state = Ui.Text("", "subtle");
    private readonly TextBlock _subtitle = Ui.Text("", "subtle");
    private readonly Grid _detail;
    private readonly StackPanel _buttons = Ui.Inline(1);
    private readonly Button _more;
    private readonly Dictionary<ToolbarAction, Button> _icons = [];
    private Room? _room;
    private bool _hover;
    private bool? _connected;
    private int _pending = -1;
    private (bool Small, bool Avatar, int Slots)? _capacity;

    static WindowHeader()
    {
        BackgroundProperty.OverrideDefaultValue<WindowHeader>(Brushes.Transparent);
    }

    internal WindowHeader(DesktopShell shell)
    {
        _shell = shell;
        _commands = shell.Commands;
        _back = Ui.Icon("\uE72B", "返回", _shell.Back);
        _portrait = new Portrait(shell.Context.Images, 30);
        _avatar = Ui.Button("", OpenRoom);
        _avatar.Content = _portrait;
        _avatar.Padding = new Thickness(0);
        _avatar.Margin = new Thickness(2, 0, 8, 0);
        _detail = Ui.Row("Auto,*", _state, _subtitle);
        _detail.ColumnSpacing = 7;
        _more = Ui.Icon("\uE712", "更多操作", OpenMenu);
        StackPanel description = Ui.Stack(0, _title, _detail);
        description.VerticalAlignment = VerticalAlignment.Center;
        Grid layout = Ui.Row("Auto,Auto,*,Auto,Auto", _back, _avatar, description, _buttons, _more);
        layout.Margin = new Thickness(7, 4);
        layout.Background = Brushes.Transparent;
        Content = layout;
        Ui.AttachMenu(this, Menu);
        PointerPressed += (_, args) =>
        {
            if (args.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            {
                _shell.Window.BeginMoveDrag(args);
            }
        };
        PointerEntered += (_, _) => Hover(true);
        PointerExited += (_, _) => Hover(false);
        SizeChanged += (_, _) => Fit();
        _detail.SizeChanged += (_, _) => FitSubtitle();
        _state.SizeChanged += (_, _) => FitSubtitle();
        foreach (ToolbarItem item in shell.Settings.DefaultToolbar)
        {
            Button button = Ui.Icon(WindowCommands.Icon(item.Action), item.Label, () => Invoke(item.Action));
            _icons.Add(item.Action, button);
        }
    }

    private bool Chat => _shell.Page == Screen.Chat;

    internal void Configure()
    {
        _buttons.Children.Clear();
        foreach (ToolbarItem item in _shell.Settings.Toolbar)
        {
            _buttons.Children.Add(_icons[item.Action]);
        }

        _back.IsVisible = _shell.CanGoBack || Chat;
        Ui.Hint(_back, Chat ? "切换直播间" : "返回");
        _detail.IsVisible = Chat;
        _title.Margin = new Thickness(_back.IsVisible ? 2 : 7, 0, 0, 0);
        _title.Text = _shell.Page switch
        {
            Screen.Chat => _room?.Name ?? "直播间",
            Screen.Settings => "设置",
            Screen.Login => "扫码登录",
            _ => _shell.Context.Demo ? "浮幕 · 离线演示" : "浮幕"
        };
        _pending = -1;
        RefreshAvailability();
    }

    internal void SetRoom(Room? room)
    {
        _room = room;
        _portrait.Set(room?.Name ?? "", room?.Avatar);
        if (Chat)
        {
            _title.Text = room?.Name ?? "直播间";
        }
        _subtitle.Text = string.Join(" · ", new[] { room?.Area, room?.Title }.Where(t => !string.IsNullOrEmpty(t)));
        ToolTip.SetTip(_title, Chat ? _subtitle.Text : null);
        ToolTip.SetTip(_detail, _subtitle.Text);
        Ui.Hint(_avatar, _shell.Context.Demo ? "离线演示" : "打开直播间");
    }

    internal void SetStatus(string text, bool connected)
    {
        _state.Text = _shell.Context.Demo ? "离线演示" : text;
        if (_connected != connected)
        {
            _connected = connected;
            _state.Classes.Set("mint", connected);
        }
    }

    private void Hover(bool hover)
    {
        _hover = hover;
        Fit(force: true);
    }

    internal void RefreshAvailability()
    {
        Refresh();
        Fit(force: true);
    }

    private void FitSubtitle()
    {
        // 留不下分区和一小段标题时，只保留连接状态。完整信息可悬停查看。
        _subtitle.IsVisible = _detail.Bounds.Width - _state.Bounds.Width >= 90;
    }

    private void Fit(bool force = false)
    {
        double width = Bounds.Width;
        bool small = Chat && width < 280;
        bool avatar = Chat && width >= 307;
        double reserved = avatar ? 179 : 145;
        int space = (int)Math.Max(0, (width - reserved) / 29);
        if (!force && _capacity == (small, avatar, space))
        {
            return;
        }
        _capacity = (small, avatar, space);
        Height = small ? 40 : Chat ? 52 : 46;
        _title.FontSize = small ? 13 : 15;
        _detail.IsVisible = Chat && !small;
        _avatar.IsVisible = avatar;
        foreach (ToolbarItem item in _shell.Settings.Toolbar)
        {
            bool visible = Chat
                ? item.Visibility == ToolbarVisibility.Visible
                    || _hover && item.Visibility == ToolbarVisibility.OnHover
                : item.Action is ToolbarAction.Pin or ToolbarAction.Hide
                    || item.Action == ToolbarAction.Settings && _shell.Page == Screen.Rooms;
            Button button = _icons[item.Action];
            button.IsVisible = visible && _commands.Available(item.Action) && space-- > 0;
        }
    }

    internal void Refresh()
    {
        foreach ((ToolbarAction action, Button button) in _icons)
        {
            bool active = _commands.Active(action);
            if (button.Classes.Contains("active") != active)
            {
                button.Classes.Set("active", active);
            }
            bool enabled = _commands.Enabled(action);
            if (button.IsEnabled != enabled)
            {
                button.IsEnabled = enabled;
            }
        }
        int pending = _shell.Timeline.Feed.TotalUnread;
        if (_pending != pending)
        {
            _pending = pending;
            Ui.Hint(_icons[ToolbarAction.MarkRead], pending > 0 ? $"全部已读 · {pending} 条未读" : "全部已读");
        }
    }

    private void OpenRoom()
    {
        if (!_shell.Context.Demo && _room != null)
        {
            _shell.Desktop.Open($"https://live.bilibili.com/{_room.RoomId}");
        }
    }

    private void Invoke(ToolbarAction action) => _commands.Invoke(action, _icons[action]);

    private void OpenMenu() => Ui.OpenMenu(_more, Menu(), true);

    internal void OpenActions(Control anchor) => Ui.OpenMenu(anchor, Menu(), true);

    private IEnumerable<Control> Menu()
    {
        if (Chat)
        {
            yield return Ui.Menu("切换直播间", () => _shell.Navigate(Screen.Rooms), "\uE8AB");
            if (!_shell.Context.Demo)
            {
                yield return Ui.Menu("打开直播间", OpenRoom, "\uE8A7");
            }
        }
        else if (_shell.Session != null)
        {
            yield return Ui.Menu("返回直播间", () => _shell.Navigate(Screen.Chat), "\uE72B");
        }

        foreach (ToolbarItem item in _shell.Settings.Toolbar)
        {
            ToolbarAction action = item.Action;
            if (!_commands.Available(action) || action == ToolbarAction.Settings && _shell.Page == Screen.Settings)
            {
                continue;
            }
            string icon = _commands.Active(action) ? "\uE73E" : WindowCommands.Icon(action);
            yield return Ui.Menu(item.Label, () => _commands.Invoke(action, _more), icon, _commands.Enabled(action));
        }
    }
}
