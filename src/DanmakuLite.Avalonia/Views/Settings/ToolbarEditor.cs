using Avalonia.Automation;
using DanmakuLite.Desktop.Shell;

namespace DanmakuLite.Desktop.Views.Settings;

internal sealed class ToolbarEditor
{
    private static readonly string[] Labels = ["显示", "悬停", "收纳"];
    private readonly DesktopShell _shell;
    private readonly StackPanel _rows = Ui.Stack(0);
    private readonly Button _reset;
    private IPointer? _pointer;
    private int _source = -1;
    private int _target = -1;
    private bool _narrow;
    private AppSettings Settings => _shell.Settings;
    internal Disclosure Section { get; }

    internal ToolbarEditor(DesktopShell shell)
    {
        _shell = shell;
        Section = new Disclosure("快捷按钮", Build);
        _reset = Ui.Button($"恢复{Settings.CurrentPreset}默认顺序和显示方式", () =>
        {
            Settings.Toolbar = Settings.DefaultToolbar;
            Changed(reorder: true);
        }, "link");
        Refresh();
    }

    private Control Build()
    {
        Button actions = new() { Content = "快捷菜单", Classes = { "link" } };
        actions.Click += (_, _) => _shell.Header.OpenActions(actions);
        StackPanel buttons = Ui.Inline(0, actions, _reset);
        actions.FontSize = _reset.FontSize = 12;
        buttons.Margin = new Thickness(0, -4, 0, 0);
        buttons.HorizontalAlignment = HorizontalAlignment.Right;
        TextBlock usage = Ui.Text("拖动手柄或点箭头排序。越靠下的「显示」按钮越靠右，窄窗时优先保留。", "subtle", true);
        TextBlock hint = Ui.Text("移到快捷栏或 ‹ 上，向左展开隐藏的按钮。「收纳」仅在快捷菜单中显示。", "subtle", true);
        StackPanel body = Ui.Stack(5, usage, _rows, hint, buttons);
        body.Margin = new Thickness(0, 0, 0, 5);
        _rows.SizeChanged += (_, e) =>
        {
            bool narrow = e.NewSize.Width < 300;
            if (e.NewSize.Width > 0 && _narrow != narrow)
            {
                _narrow = narrow;
                Render();
            }
        };
        Render();
        return body;
    }

    internal void Refresh()
    {
        int visible = Settings.Toolbar.Count(item => item.Visibility == ToolbarVisibility.Visible);
        int hover = Settings.Toolbar.Count(item => item.Visibility == ToolbarVisibility.OnHover);
        Section.Summary = $"显示 {visible} · 悬停 {hover}";
        _reset.IsEnabled = !Settings.Toolbar.SequenceEqual(Settings.DefaultToolbar);
    }

    private void Render()
    {
        Cancel();
        _rows.Children.Clear();
        for (int i = 0; i < Settings.Toolbar.Length; i++)
        {
            _rows.Children.Add(Row(i));
        }
    }

    private Grid Row(int index)
    {
        ToolbarItem item = Settings.Toolbar[index];
        Border grip = Grip(index, item.Label);
        TextBlock icon = Ui.Glyph(WindowCommands.Icon(item.Action), 14);
        icon.Classes.Add("subtle");
        icon.Width = 22;
        TextBlock label = Ui.Text(item.Label);
        label.FontSize = 12;
        Grid title = Ui.Row("22,*", icon, label);
        title.IsHitTestVisible = false;
        Button up = Arrow("\uE70E", "上移", item.Label, index, -1);
        Button down = Arrow("\uE70D", "下移", item.Label, index, 1);
        SegmentPicker choices = new(Labels, (int)item.Visibility, mode =>
        {
            ToolbarItem[] items = [.. Settings.Toolbar];
            items[index] = item with { Visibility = (ToolbarVisibility)mode };
            Settings.Toolbar = items;
            Changed(reorder: false);
        }, 24, 12);
        for (int i = 0; i < Labels.Length; i++)
        {
            AutomationProperties.SetName(choices[i], $"{item.Label} · {Labels[i]}");
        }
        choices.VerticalAlignment = VerticalAlignment.Center;
        Grid row = Ui.Row(_narrow ? "20,*,25,25,0" : "20,*,25,25,114", grip, title, up, down, choices);
        row.RowDefinitions = new RowDefinitions(_narrow ? "34,34" : "34");
        if (_narrow)
        {
            Grid.SetColumn(choices, 0);
            Grid.SetColumnSpan(choices, 4);
            Grid.SetRow(choices, 1);
        }
        else
        {
            choices.Margin = new Thickness(4, 0, 0, 0);
        }
        return row;
    }

    private Button Arrow(string glyph, string title, string label, int index, int offset)
    {
        Button button = Ui.Icon(glyph, title, () => Move(index, index + offset));
        button.Content = Ui.Glyph(glyph, 11);
        button.Width = 25;
        button.IsEnabled = (uint)(index + offset) < Settings.Toolbar.Length;
        AutomationProperties.SetName(button, title + label);
        return button;
    }

    private Border Grip(int index, string label)
    {
        Border grip = Ui.Grip("拖动调整顺序", StandardCursorType.SizeNorthSouth);
        AutomationProperties.SetName(grip, "拖动" + label);
        grip.PointerPressed += (_, e) =>
        {
            if (_pointer == null && e.GetCurrentPoint(grip).Properties.IsLeftButtonPressed)
            {
                _source = _target = index;
                _pointer = e.Pointer;
                grip.Focus();
                grip.Classes.Add("dragging");
                ToolTip.SetIsOpen(grip, false);
                e.Pointer.Capture(grip);
                e.Handled = true;
            }
        };
        grip.PointerMoved += (_, e) =>
        {
            if (e.Pointer == _pointer && _rows.Children.Count > 0)
            {
                double y = e.GetPosition(_rows).Y;
                int target = Math.Clamp((int)Math.Floor(y / (_narrow ? 68 : 34)), 0, _rows.Children.Count - 1);
                if (_target != target)
                {
                    Highlight(false);
                    _target = target;
                    if (_target != _source)
                    {
                        Highlight(true);
                        _rows.Children[_target].BringIntoView();
                    }
                }
            }
        };
        grip.PointerReleased += (_, e) =>
        {
            if (_pointer == e.Pointer)
            {
                int target = _target;
                Cancel();
                Move(index, target);
                e.Handled = true;
            }
        };
        grip.PointerCaptureLost += (_, _) =>
        {
            grip.Classes.Remove("dragging");
            if (index == _source)
            {
                Cancel();
            }
        };
        grip.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                Cancel();
                e.Handled = true;
            }
            else if (_pointer == null && e.Key is Key.Up or Key.Down)
            {
                Move(index, index + (e.Key == Key.Up ? -1 : 1));
                e.Handled = true;
            }
        };
        return grip;
    }

    private void Highlight(bool on)
    {
        if (_target >= 0 && _target < _rows.Children.Count)
        {
            _rows.Children[_target].Classes.Set("drop-target", on);
        }
    }

    private void Cancel()
    {
        Highlight(false);
        IPointer? pointer = _pointer;
        _pointer = null;
        _source = _target = -1;
        pointer?.Capture(null);
    }

    private void Move(int from, int to)
    {
        List<ToolbarItem> items = [.. Settings.Toolbar];
        if (from == to || (uint)from >= items.Count || (uint)to >= items.Count)
        {
            return;
        }
        ToolbarItem item = items[from];
        items.RemoveAt(from);
        items.Insert(to, item);
        Settings.Toolbar = [.. items];
        Changed(reorder: true);
        if (_rows.Children[to] is Grid row)
        {
            row.Children[0].Focus();
            row.BringIntoView();
        }
    }

    private void Changed(bool reorder)
    {
        _shell.Header.Configure();
        _shell.ScheduleSave();
        if (reorder)
        {
            Render();
        }
        Refresh();
    }
}
