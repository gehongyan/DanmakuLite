using Avalonia.Automation;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace DanmakuLite.Desktop.Controls;

internal static class Ui
{
    internal static readonly FontFamily Symbols = new("Segoe Fluent Icons, Segoe MDL2 Assets");

    internal static Image Logo(double size)
    {
        Image image = new() { Width = size, Height = size, Stretch = Stretch.Uniform };
        image.Bind(Image.SourceProperty, image.GetResourceObservable("Logo"));
        return image;
    }

    internal static TextBlock Text(string text, string? style = null, bool wrap = false)
    {
        TextBlock block = new OverlayText
        {
            Text = text,
            VerticalAlignment = VerticalAlignment.Center,
            TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap,
            TextTrimming = wrap ? TextTrimming.None : TextTrimming.CharacterEllipsis
        };
        if (style != null)
        {
            block.Classes.Add(style);
        }
        return block;
    }

    internal static TextBlock Glyph(string icon, double size = 16) => new OverlayText
    {
        Text = icon,
        FontFamily = Symbols,
        FontSize = size,
        VerticalAlignment = VerticalAlignment.Center,
        HorizontalAlignment = HorizontalAlignment.Center
    };

    internal static Grid TranslationMark()
    {
        Grid mark = new() { Width = 18, Height = 16, VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetName(mark, "译文");
        mark.Children.Add(Letter("文", HorizontalAlignment.Left, VerticalAlignment.Top));
        mark.Children.Add(Letter("A", HorizontalAlignment.Right, VerticalAlignment.Bottom));
        return mark;

        static OverlayText Letter(string value, HorizontalAlignment horizontal, VerticalAlignment vertical) => new()
        {
            Text = value,
            FontSize = 10,
            FontWeight = FontWeight.SemiBold,
            Classes = { "mint" },
            HorizontalAlignment = horizontal,
            VerticalAlignment = vertical
        };
    }

    internal static Button Button(string label, Action click, string? style = null)
    {
        Button button = new() { Content = label };
        if (style != null)
        {
            button.Classes.Add(style);
        }
        button.Click += (_, _) => click();
        return button;
    }

    internal static Button Icon(string icon, string title, Action click)
    {
        Button button = Button(title, click, "icon");
        button.Content = Glyph(icon);
        Hint(button, title);
        return button;
    }

    internal static void Hint(Control control, string title)
    {
        AutomationProperties.SetName(control, title);
        ToolTip.SetTip(control, title);
        ToolTip.SetShowDelay(control, 450);
    }

    internal static StackPanel Stack(double spacing, params Control[] children) =>
        Stack(Orientation.Vertical, spacing, children);

    internal static StackPanel Inline(double spacing, params Control[] children) =>
        Stack(Orientation.Horizontal, spacing, children);

    private static StackPanel Stack(Orientation orientation, double spacing, Control[] children)
    {
        StackPanel panel = new() { Orientation = orientation, Spacing = spacing };
        panel.Children.AddRange(children);
        return panel;
    }

    internal static Grid Row(string columns, params Control[] children)
    {
        Grid grid = new() { ColumnDefinitions = new ColumnDefinitions(columns) };
        for (int i = 0; i < children.Length; i++)
        {
            Grid.SetColumn(children[i], i);
            grid.Children.Add(children[i]);
        }
        return grid;
    }

    internal static Grid Rows(string rows, params Control[] children)
    {
        Grid grid = new() { RowDefinitions = new RowDefinitions(rows) };
        for (int i = 0; i < children.Length; i++)
        {
            Grid.SetRow(children[i], i);
            grid.Children.Add(children[i]);
        }
        return grid;
    }

    internal static ScrollViewer Scroll(Control child, bool horizontal = false) => new()
    {
        Content = child,
        HorizontalScrollBarVisibility = horizontal ? ScrollBarVisibility.Hidden : ScrollBarVisibility.Disabled,
        VerticalScrollBarVisibility = horizontal ? ScrollBarVisibility.Disabled : ScrollBarVisibility.Auto
    };

    internal static Border Rule()
    {
        Border rule = new() { Height = 1, IsHitTestVisible = false };
        rule.Bind(Border.BackgroundProperty, rule.GetResourceObservable("Line"));
        return rule;
    }

    internal static Border Card(Control content) => new() { Classes = { "panel" }, Child = content };

    internal static Border Grip(string title, StandardCursorType cursor)
    {
        Border grip = new()
        {
            Focusable = true,
            Cursor = new Cursor(cursor),
            Classes = { "grip" },
            Child = new Avalonia.Controls.Shapes.Path
            {
                Classes = { "dots" },
                Data = Geometry.Parse("M0,0 h2 v2 h-2 z M5,0 h2 v2 h-2 z M0,5 h2 v2 h-2 z "
                    + "M5,5 h2 v2 h-2 z M0,10 h2 v2 h-2 z M5,10 h2 v2 h-2 z"),
                IsHitTestVisible = false,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            }
        };
        Hint(grip, title);
        return grip;
    }

    internal static MenuItem Menu(string label, Action click, string? icon = null, bool enabled = true)
    {
        MenuItem item = new() { Header = label, IsEnabled = enabled };
        if (icon != null)
        {
            TextBlock glyph = Glyph(icon, 14);
            glyph.Bind(TextBlock.ForegroundProperty, glyph.GetResourceObservable("Mint"));
            item.Icon = glyph;
        }
        item.Click += (_, _) => click();
        return item;
    }

    internal static ContextMenu? OpenMenu(Control anchor, IEnumerable<Control> items, bool below = false)
    {
        if (!anchor.IsAttachedToVisualTree())
        {
            return null;
        }
        ContextMenu menu = new() { ItemsSource = items.ToArray() };
        if (menu.ItemCount == 0)
        {
            return null;
        }
        if (below)
        {
            menu.Placement = PlacementMode.BottomEdgeAlignedRight;
            if (anchor is Button button && TopLevel.GetTopLevel(button) is { } root)
            {
                CloseOnRepeat(root, button, menu);
            }
        }
        menu.Open(anchor);
        return menu;
    }

    private static void CloseOnRepeat(TopLevel root, Button button, ContextMenu menu)
    {
        // 在菜单转交这次按下前处理原按钮，避免松开时重新打开。菜单本身的操作仍交给框架。
        root.AddHandler(InputElement.PointerPressedEvent, Pressed, RoutingStrategies.Tunnel);
        menu.Closed += (_, _) => root.RemoveHandler(InputElement.PointerPressedEvent, Pressed);

        void Pressed(object? sender, PointerPressedEventArgs e)
        {
            if (e.Source is Visual source && !menu.IsVisualAncestorOf(source)
                && e.GetCurrentPoint(button).Properties.PointerUpdateKind == PointerUpdateKind.LeftButtonPressed
                && new Rect(button.Bounds.Size).Contains(e.GetPosition(button)))
            {
                e.Handled = true;
                menu.Close();
            }
        }
    }

    internal static void AttachMenu(Control owner, Func<IEnumerable<Control>> build)
    {
        owner.ContextRequested += (_, e) =>
        {
            e.Handled = true;
            OpenMenu(owner, build());
        };
    }
}
