using System.Windows.Automation;
using System.Windows.Controls.Primitives;
using System.Windows.Shapes;
using DanmakuLite.Models;
using DanmakuLite.Models.Settings;
using DanmakuLite.Views.Workspace;

namespace DanmakuLite.Views.Toolbar;

// 标题栏右键与设置页共用同一个快捷菜单，收纳只影响标题栏按钮。
internal sealed class ShortcutBar : StackPanel
{
    private readonly Dictionary<ToolbarAction, Button> _buttons = [];
    private readonly Dictionary<ToolbarAction, MenuItem> _commands = [];
    private readonly Button _more = Icon("\uE712");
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
    internal ContextMenu Menu { get; } = new();
    internal ContextMenu PanelMenu { get; } = new();
    internal event Action<ToolbarAction>? ActionRequested;

    public ShortcutBar()
    {
        Orientation = Orientation.Horizontal;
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
        _more.ToolTip = "更多快捷操作";
        AutomationProperties.SetName(_more, "更多快捷操作");
        _more.Click += (_, _) => OpenMenu(_more);
        PanelMenu.Closed += (_, _) => PanelMenu.ClearValue(ContextMenu.PlacementTargetProperty);
        Menu.Closed += (_, _) =>
        {
            Menu.ClearValue(ContextMenu.PlacementTargetProperty);
            Menu.ClearValue(ContextMenu.PlacementProperty);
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
        { Content = glyph, Focusable = false };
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

    internal void Configure(ToolbarItem[] order, Screen screen, double width, bool hover, bool split = false)
    {
        if (!ReferenceEquals(_order, order))
        {
            _order = order;
            Menu.Items.Clear();
            Children.Clear();
            foreach (ToolbarItem item in order)
            {
                Children.Add(_buttons[item.Action]);
                Menu.Items.Add(_commands[item.Action]);
            }
            Children.Add(_more);
        }
        double size = width < 300 ? 26 : width < 360 ? 28 : 30;
        // 给标题和拖动区预留空间。只在本来要显示的按钮放不下时添加省略号。
        double reserve = screen == Screen.Rooms ? 168 : width < 290 ? 111 : 155;
        int slots = Math.Max(1, (int)((width - reserve) / size));
        _commands[ToolbarAction.MarkCurrentRead].Visibility =
            screen == Screen.Chat && split ? Visibility.Collapsed : Visibility.Visible;
        bool Show(ToolbarItem item) =>
            (item.Action != ToolbarAction.AddPanel || screen == Screen.Chat)
            && (item.Action != ToolbarAction.MarkCurrentRead || screen == Screen.Chat && !split)
            && (screen is Screen.Chat or Screen.Rooms || item.Action is ToolbarAction.Hide or ToolbarAction.Exit)
            && (item.Visibility == ToolbarVisibility.Visible || item.Visibility == ToolbarVisibility.OnHover && hover);
        bool overflow = order.Count(Show) > slots;
        if (overflow)
        {
            slots--;
        }

        foreach (ToolbarItem item in order)
        {
            Button button = _buttons[item.Action];
            button.Width = size;
            button.Visibility = Show(item) && slots-- > 0 ? Visibility.Visible : Visibility.Collapsed;
        }
        _more.Width = size;
        _more.Visibility = overflow ? Visibility.Visible : Visibility.Collapsed;
    }
}
