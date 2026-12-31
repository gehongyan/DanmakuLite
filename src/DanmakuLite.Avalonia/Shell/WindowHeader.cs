using System.Globalization;
using Avalonia.Controls.Shapes;
using DanmakuLite.Desktop.Controls.Images;

namespace DanmakuLite.Desktop.Shell;

internal sealed class WindowHeader : UserControl
{
    private readonly DesktopShell _shell;
    private readonly WindowCommands _commands;
    private readonly Button _back;
    private readonly Button _avatar;
    private readonly Portrait _portrait;
    private readonly Button _roomButton;
    private readonly Image _mark = Ui.Logo(24);
    private readonly TextBlock _title = Ui.Text("浮幕", "title");
    private readonly TextBlock _name = Ui.Text("", "title", true);
    private readonly TextBlock _state = Ui.Text("", "subtle");
    private readonly TextBlock _number = Ui.Text("", "subtle");
    private readonly TextBlock _roomTitle = Ui.Text("");
    private readonly TextBlock _area = Ui.Text("", "subtle");
    private readonly Ellipse _light = new() { Width = 6, Height = 6, Classes = { "connected-dot" } };
    private readonly Grid _status;
    private readonly StackPanel _section;
    private readonly Border _header = new() { Padding = new Thickness(9, 2, 8, 0), Background = Brushes.Transparent };
    private readonly Border _details;
    private readonly Button _more;
    private readonly Dictionary<ToolbarAction, Button> _icons = [];
    private Room? _room;
    private int _pending = -1;
    private (bool Chat, bool Compact, bool Avatar, bool Number)? _capacity;

    static WindowHeader()
    {
        BackgroundProperty.OverrideDefaultValue<WindowHeader>(Brushes.Transparent);
    }

    internal WindowHeader(DesktopShell shell)
    {
        _shell = shell;
        _commands = shell.Commands;
        _back = Ui.Icon("\uE72B", "返回 (Esc)", _shell.Back);
        _section = Ui.Inline(8, _mark, _title);
        _section.Margin = new Thickness(4, 0, 0, 0);
        _portrait = new Portrait(shell.Context.Images, 34);
        _avatar = Ui.Button("", OpenRoom, "portrait");
        _avatar.Content = _portrait;
        _name.Bind(TextBlock.ForegroundProperty, _name.GetResourceObservable("Ink"));
        _state.FontSize = _number.FontSize = _area.FontSize = 11;
        _number.Margin = new Thickness(6, 0, 0, 0);
        _light.Margin = new Thickness(0, 1, 5, 0);
        _light.VerticalAlignment = VerticalAlignment.Center;
        _status = Ui.Row("Auto,Auto,*", _light, _state, _number);
        _status.Margin = new Thickness(0, 1, 0, 0);
        Grid room = Ui.Row("*,Auto", _name, Ui.Glyph("\uE70D", 10));
        room.HorizontalAlignment = HorizontalAlignment.Left;
        room.ColumnSpacing = 4;
        _roomButton = Ui.Button("切换直播间", () => _shell.Navigate(Screen.Rooms));
        _roomButton.Content = Ui.Stack(0, room, _status);
        _roomButton.Padding = new Thickness(3, 0);
        _roomButton.Margin = new Thickness(0, 0, 6, 0);
        _roomButton.HorizontalContentAlignment = HorizontalAlignment.Left;
        Ui.AttachMenu(_roomButton, RoomMenu);
        _roomTitle.FontWeight = FontWeight.Medium;
        _area.Margin = new Thickness(0, 1, 0, 0);
        _details = new Border
        {
            BorderThickness = new Thickness(1, 0, 0, 0),
            Padding = new Thickness(10, 0, 6, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Child = Ui.Stack(0, _roomTitle, _area)
        };
        _details.Bind(Border.BorderBrushProperty, _details.GetResourceObservable("Line"));
        _more = Ui.Icon("\uE712", "更多快捷操作", OpenMore);
        _more.Focusable = false;
        Strip = new ShortcutStrip(_more);
        Grid identity = Ui.Row("Auto,Auto,Auto,*", _back, _section, _avatar, _roomButton);
        _header.Child = new HeaderSurface(identity, _details, Strip);
        _header.Bind(Border.BorderBrushProperty, _header.GetResourceObservable("Line"));
        Content = _header;
        Ui.AttachMenu(this, () => Menu(this));
        SizeChanged += (_, _) => Fit();
        foreach (ToolbarItem item in shell.Settings.DefaultToolbar)
        {
            Button button = Ui.Icon(WindowCommands.Icon(item.Action), item.Label, () => Invoke(item.Action));
            button.Focusable = false;
            ToolTip.SetShowOnDisabled(button, true);
            _icons.Add(item.Action, button);
        }
    }

    internal ShortcutStrip Strip { get; }
    private bool Chat => _shell.Page == Screen.Chat;

    internal void Configure()
    {
        Strip.Collapse();
        _back.IsVisible = _shell.CanGoBack && !Chat;
        _section.IsVisible = !Chat;
        _mark.IsVisible = !_back.IsVisible;
        _roomButton.IsVisible = Chat;
        _title.Text = _shell.Page switch
        {
            Screen.Settings => "设置",
            Screen.Login => "扫码登录",
            Screen.Rooms when _shell.Session == null => "浮幕 · 选择直播间",
            _ => "选择直播间"
        };
        _pending = -1;
        RefreshAvailability();
    }

    internal void SetRoom(Room? room)
    {
        _room = room;
        _portrait.Set(room?.Name ?? "", room?.Avatar);
        _name.Text = room?.Name ?? "直播间";
        _number.Text = room?.RoomId.ToString(CultureInfo.InvariantCulture);
        _roomTitle.Text = room?.Title.ReplaceLineEndings(" ").Trim();
        _area.Text = room?.Area.ReplaceLineEndings(" ").Trim();
        _roomTitle.IsVisible = !string.IsNullOrEmpty(_roomTitle.Text);
        _area.IsVisible = !string.IsNullOrEmpty(_area.Text);
        _details.Tag = Chat && (_roomTitle.IsVisible || _area.IsVisible);
        _header.Child?.InvalidateMeasure();
        string summary = string.Join("\n", new[] { $"{_name.Text} · {_number.Text}", _roomTitle.Text, _area.Text }
            .Where(line => !string.IsNullOrEmpty(line)));
        Ui.Hint(_roomButton, $"{summary}\n切换直播间");
        Ui.Hint(_avatar, _shell.Context.Demo ? "离线演示" : $"{summary}\n打开直播间");
        ToolTip.SetTip(_details, summary);
    }

    internal void SetStatus(string text, bool connected)
    {
        _state.Text = _shell.Context.Demo ? "离线演示" : text;
        _state.Classes.Set("mint", connected);
        _light.Classes.Set("live", connected);
    }

    internal void RefreshAvailability()
    {
        Refresh();
        List<Button> visible = [];
        List<Button> hover = [];
        foreach (ToolbarItem item in _shell.Settings.Toolbar)
        {
            if (item.Visibility != ToolbarVisibility.Overflow && OnBar(item.Action))
            {
                (item.Visibility == ToolbarVisibility.OnHover ? hover : visible).Add(_icons[item.Action]);
            }
        }
        Strip.Configure([.. visible], [.. hover]);
        Fit();
    }

    private bool OnBar(ToolbarAction action) => action switch
    {
        ToolbarAction.Hide or ToolbarAction.Exit => true,
        ToolbarAction.AddPanel => Chat,
        ToolbarAction.MarkCurrentRead => Chat && !_shell.Timeline.Workspace.Split,
        _ => _shell.Page is Screen.Chat or Screen.Rooms
    };

    private void Fit()
    {
        double width = Bounds.Width > 0 ? Bounds.Width + 2 : _shell.Window.Width;
        bool compact = Chat && (width < 280 || _shell.Settings.Height < 260);
        bool avatar = Chat && width >= (compact ? 260 : 290);
        bool number = width >= 336;
        if (_capacity == (Chat, compact, avatar, number))
        {
            return;
        }
        _capacity = (Chat, compact, avatar, number);
        _header.MinHeight = compact ? 38 : Chat ? 55 : 49;
        _header.BorderThickness = new Thickness(0, 0, 0, Chat && !compact ? 0 : 1);
        _name.FontSize = compact ? 13 : 15;
        _portrait.Resize(compact ? 23 : 34);
        _avatar.IsVisible = avatar;
        _status.IsVisible = Chat && !compact;
        _number.IsVisible = number;
    }

    internal void Refresh()
    {
        foreach (ToolbarItem item in _shell.Settings.Toolbar)
        {
            Button button = _icons[item.Action];
            bool active = _commands.Active(item.Action);
            bool changed = button.Classes.Contains("active") != active;
            if (changed)
            {
                button.Classes.Set("active", active);
                if (item.Action == ToolbarAction.Pause)
                {
                    button.Content = Ui.Glyph(active ? "\uE768" : WindowCommands.Icon(item.Action));
                }
            }
            bool enabled = _commands.Enabled(item.Action);
            if (button.IsEnabled != enabled)
            {
                button.IsEnabled = enabled;
                changed = true;
            }
            if (_pending < 0 || changed ||
                item.Action == ToolbarAction.MarkRead && _pending != _shell.Timeline.Feed.TotalUnread)
            {
                Ui.Hint(button, _commands.Label(item));
            }
        }
        _pending = _shell.Timeline.Feed.TotalUnread;
    }

    private void OpenRoom()
    {
        if (!_shell.Context.Demo && _room != null)
        {
            _shell.Desktop.Open($"https://live.bilibili.com/{_room.RoomId}");
        }
    }

    internal IEnumerable<Control> RoomMenu()
    {
        if (_room == null)
        {
            yield break;
        }
        string number = _room.RoomId.ToString(CultureInfo.InvariantCulture);
        yield return Ui.Menu("打开直播间", OpenRoom, "\uE8A7", !_shell.Context.Demo);
        yield return Ui.Menu("复制直播间链接", () => _shell.Desktop.Copy($"https://live.bilibili.com/{number}"), "\uE71B");
        yield return Ui.Menu("复制房间号", () => _shell.Desktop.Copy(number), "\uE8C8");
        if (_shell.Mini)
        {
            yield return Ui.Menu("还原窗口", _shell.Back, "\uE923");
        }
        yield return Ui.Menu("性能与诊断", _shell.Diagnostics.Open, "\uE9D9");
    }

    private void Invoke(ToolbarAction action) => _commands.Invoke(action, _icons[action]);

    private void OpenMore() => OpenActions(_more);

    internal void OpenActions(Control anchor)
    {
        if (Ui.OpenMenu(anchor, Menu(anchor), true) is { } menu)
        {
            Strip.MenuOpened(menu);
        }
    }

    private IEnumerable<Control> Menu(Control anchor)
    {
        foreach (ToolbarItem item in _shell.Settings.Toolbar)
        {
            ToolbarAction action = item.Action;
            if (action == ToolbarAction.MarkCurrentRead && Chat && _shell.Timeline.Workspace.Split)
            {
                continue;
            }
            if (action == ToolbarAction.Settings)
            {
                yield return Ui.Menu("性能与诊断", _shell.Diagnostics.Open, "\uE9D9");
            }
            bool enabled = _commands.Enabled(action)
                && !(action == ToolbarAction.Settings && _shell.Page == Screen.Settings);
            yield return Ui.Menu(_commands.Label(item), () => _commands.Invoke(action, anchor),
                _commands.Active(action) ? "\uE73E" : WindowCommands.Icon(action), enabled);
        }
    }
}
