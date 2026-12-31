using System.Windows.Automation;
using System.Windows.Controls.Primitives;
using System.Windows.Shapes;
using DanmakuLite.Models;
using DanmakuLite.Models.Settings;
using DanmakuLite.Views.Workspace;

namespace DanmakuLite.Views.Toolbar;

// 标题栏右键与设置页共用同一个快捷菜单，收纳只影响标题栏按钮。
internal sealed class ShortcutBar : ShortcutPanel
{
    private readonly Dictionary<ToolbarAction, Button> _buttons = [];
    private readonly Dictionary<ToolbarAction, MenuItem> _commands = [];
    private readonly Ellipse _dot = new()
    {
        Width = 9,
        Height = 9,
        StrokeThickness = 1.5,
        Margin = new Thickness(0, 0, 1, 0),
        HorizontalAlignment = HorizontalAlignment.Right,
        VerticalAlignment = VerticalAlignment.Top,
        IsHitTestVisible = false,
        Visibility = Visibility.Collapsed
    };
    private ToolbarItem[]? _order;
    private Screen _screen;
    private bool _split;
    private double _size;

    protected override Button More { get; } = Icon("\uE712");
    protected override bool MenuOpen => Menu.IsOpen || PanelMenu.IsOpen;
    internal ContextMenu Menu { get; } = new();
    internal ContextMenu PanelMenu { get; } = new();
    internal event Action<ToolbarAction>? ActionRequested;
    internal event Action? DiagnosticsRequested;

    public ShortcutBar()
    {
        Menu.SetResourceReference(StyleProperty, "ActionMenu");
        _dot.SetResourceReference(Shape.FillProperty, "Gold");
        _dot.SetResourceReference(Shape.StrokeProperty, "Panel");
        foreach (ToolbarAction action in Enum.GetValues<ToolbarAction>())
        {
            string glyph = Glyph(action);
            Button button = Icon(glyph);
            button.Tag = action;
            if (action == ToolbarAction.Settings)
            {
                Grid grid = new()
                { Width = 23, Height = 23 };
                grid.Children.Add(new TextBlock
                {
                    Text = glyph,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                });
                grid.Children.Add(_dot);
                button.Content = grid;
            }
            button.Click += (_, _) => ActionRequested?.Invoke(action);
            _buttons[action] = button;
            MenuItem command = new()
            { Tag = action, Icon = glyph };
            command.Click += (_, _) => ActionRequested?.Invoke(action);
            _commands[action] = command;
        }
        More.ToolTip = "更多快捷操作";
        AutomationProperties.SetName(More, "更多快捷操作");
        More.Click += (_, _) => OpenMenu(More);
        PanelMenu.Closed += (_, _) =>
        {
            PanelMenu.ClearValue(ContextMenu.PlacementTargetProperty);
            CloseAfterLeave();
        };
        Menu.Closed += (_, _) =>
        {
            Menu.ClearValue(ContextMenu.PlacementTargetProperty);
            Menu.ClearValue(ContextMenu.PlacementProperty);
            CloseAfterLeave();
        };
    }

    internal void OpenMenu(FrameworkElement source)
    {
        Menu.PlacementTarget = source;
        Menu.Placement = PlacementMode.Bottom;
        Menu.IsOpen = true;
    }

    internal void OpenPanelMenu(MessageWorkspace workspace)
    {
        PopulatePanelMenu(workspace);
        Button button = _buttons[ToolbarAction.AddPanel];
        PanelMenu.PlacementTarget = button.IsVisible ? button : this;
        PanelMenu.Placement = PlacementMode.Bottom;
        PanelMenu.IsOpen = true;
    }

    internal void PopulatePanelMenu(MessageWorkspace workspace) => workspace.Commands.Populate(PanelMenu);

    internal static string Glyph(ToolbarAction action) => action switch
    {
        ToolbarAction.Pin => "\uE718",
        ToolbarAction.Mini => "\uE765",
        ToolbarAction.Captions => "\uE7F0",
        ToolbarAction.Composer => "\uE70F",
        ToolbarAction.Pause => "\uE769",
        ToolbarAction.OnlyUnread => "\uE71C",
        ToolbarAction.MarkCurrentRead => "\uE73A",
        ToolbarAction.MarkRead => "\uE73E",
        ToolbarAction.AddPanel => "\uE710",
        ToolbarAction.Presets => "\uE8A9",
        ToolbarAction.Settings => "\uE713",
        ToolbarAction.Hide => "\uE711",
        ToolbarAction.Exit => "\uE7E8",
        _ => throw new ArgumentOutOfRangeException(nameof(action), action, "未知的快捷操作。")
    };

    private static Button Icon(string glyph)
    {
        Button button = new()
        { Content = glyph, Focusable = false, Visibility = Visibility.Collapsed };
        ToolTipService.SetShowOnDisabled(button, true);
        button.SetResourceReference(StyleProperty, "IconButton");
        return button;
    }

    internal void SetUpdate(bool available) => _dot.Visibility = available ? Visibility.Visible : Visibility.Collapsed;

    internal bool UpdateAction(ToolbarAction action, bool enabled, string label, bool active)
    {
        Button button = _buttons[action];
        MenuItem command = _commands[action];
        if (button.IsEnabled == enabled && Equals(button.ToolTip, label) && command.IsChecked == active)
        {
            return false;
        }

        button.IsEnabled = command.IsEnabled = enabled;
        button.ToolTip = command.Header = label;
        command.IsChecked = active;
        AutomationProperties.SetName(button, label);
        button.SetResourceReference(Control.ForegroundProperty, active ? "Mint" : "Muted");
        if (active)
        {
            button.SetResourceReference(Control.BackgroundProperty, "AccentPanel");
        }
        else
        {
            button.ClearValue(Control.BackgroundProperty);
        }

        if (action == ToolbarAction.Pause)
        {
            command.Icon = button.Content = active ? "\uE768" : Glyph(action);
        }

        return true;
    }

    internal void Configure(ToolbarItem[] order, Screen screen, double width, bool split = false)
    {
        double size = width < 300 ? 26 : width < 360 ? 28 : 30;
        bool reordered = !ReferenceEquals(_order, order);
        if (!reordered && _screen == screen && _split == split && _size == size)
        {
            return;
        }

        if (reordered || _screen != screen)
        {
            Collapse();
        }
        if (reordered)
        {
            _order = order;
            SetButtonOrder(order.OrderBy(item => item.Visibility != ToolbarVisibility.OnHover)
                .Select(item => _buttons[item.Action]));
            Menu.Items.Clear();
            foreach (ToolbarItem item in order)
            {
                if (item.Action == ToolbarAction.Settings && DiagnosticsRequested != null)
                {
                    MenuItem diagnostics = new() { Header = "性能与诊断", Icon = "\uE9D9" };
                    diagnostics.Click += (_, _) => DiagnosticsRequested?.Invoke();
                    Menu.Items.Add(diagnostics);
                }
                Menu.Items.Add(_commands[item.Action]);
            }
        }

        _screen = screen;
        _size = size;
        _split = split;
        _commands[ToolbarAction.MarkCurrentRead].Visibility =
            screen == Screen.Chat && split ? Visibility.Collapsed : Visibility.Visible;

        BeginConfiguration(size);
        foreach (ToolbarItem item in order)
        {
            Button button = _buttons[item.Action];
            if (item.Visibility == ToolbarVisibility.Overflow || !Available(item.Action, screen, split))
            {
                button.Visibility = Visibility.Collapsed;
                continue;
            }

            AddAction(button, item.Visibility == ToolbarVisibility.OnHover);
        }
    }

    private static bool Available(ToolbarAction action, Screen screen, bool split) => action switch
    {
        ToolbarAction.Hide or ToolbarAction.Exit => true,
        ToolbarAction.AddPanel => screen == Screen.Chat,
        ToolbarAction.MarkCurrentRead => screen == Screen.Chat && !split,
        _ => screen is Screen.Chat or Screen.Rooms
    };
}
