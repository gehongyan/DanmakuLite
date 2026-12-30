using DanmakuLite.Presentation;
using DanmakuLite.Services.Rooms;

namespace DanmakuLite.Desktop.Views.Composer;

internal sealed class StylePicker : UserControl
{
    private readonly StyleSelection _styles;
    private readonly StackPanel _styleItems = Ui.Stack(0);

    internal StylePicker(StyleSelection styles)
    {
        _styles = styles;
        ScrollViewer scroll = Ui.Scroll(_styleItems);
        scroll.MaxHeight = 342;
        Content = scroll;
    }

    internal void Refresh()
    {
        _styleItems.Children.Clear();
        if (_styles.Options is not { } options)
        {
            return;
        }

        if (options.Modes.Count > 0)
        {
            Heading("弹幕位置");
            WrapPanel modes = new();
            foreach (DanmakuOption mode in options.Modes)
            {
                bool current = mode.Value == _styles.Current.Mode;
                Button button = Choice(mode, current, () => _ = _styles.SetModeAsync(mode.Value));
                button.Width = 86;
                button.Margin = new Thickness(0, 0, 6, 0);
                button.Content = mode.Enabled ? mode.Name : $"{mode.Name} · 锁定";
                modes.Children.Add(button);
            }
            _styleItems.Children.Add(modes);
        }

        if (options.Colors.Count > 0)
        {
            Heading("弹幕颜色");
        }
        foreach (IGrouping<string, DanmakuOption> group in options.Colors.GroupBy(item => item.Group))
        {
            WrapPanel colors = new();
            foreach (DanmakuOption color in group)
            {
                bool current = color.Value == _styles.Current.Color;
                Button button = Choice(color, current, () => _ = _styles.SetColorAsync(color.Value));
                button.Padding = default;
                button.Width = button.Height = 30;
                button.Content = Chip(color, current);
                colors.Children.Add(button);
            }
            TextBlock name = Ui.Text(group.Key, "subtle", true);
            name.IsVisible = group.Key.Length != 0;
            name.Width = 39;
            name.VerticalAlignment = VerticalAlignment.Top;
            name.Margin = new Thickness(0, 7, 0, 0);
            Grid row = Ui.Row("Auto,*", name, colors);
            row.Margin = new Thickness(0, 3, 0, 3);
            _styleItems.Children.Add(row);
        }
    }

    private void Heading(string title)
    {
        TextBlock heading = Ui.Text(title);
        heading.FontWeight = FontWeight.SemiBold;
        heading.Margin = new Thickness(0, _styleItems.Children.Count == 0 ? 2 : 13, 0, 6);
        _styleItems.Children.Add(heading);
    }

    private Button Choice(DanmakuOption item, bool current, Action select)
    {
        Button button = Ui.Button("", select);
        button.IsEnabled = item.Enabled && !_styles.Busy;
        button.Classes.Set("active", current);
        Ui.Hint(button, ComposerPanelModel.Hint(item, current));
        ToolTip.SetShowOnDisabled(button, true);
        return button;
    }

    private static Border Chip(DanmakuOption color, bool current)
    {
        Border circle = new()
        {
            Width = 21,
            Height = 21,
            Background = Swatch(color.Value),
            CornerRadius = new CornerRadius(11),
            BorderThickness = new Thickness(.75)
        };
        circle.Bind(Border.BorderBrushProperty, circle.GetResourceObservable("FrameLine"));
        if (!color.Enabled || current)
        {
            TextBlock icon = Ui.Glyph(color.Enabled ? "\uE73E" : "\uE72E", 12);
            icon.Foreground = ComposerPanelModel.DarkInk(color.Value) ? Brushes.Black : Brushes.White;
            circle.Child = icon;
        }
        return circle;
    }

    internal static SolidColorBrush Swatch(int color) => new(Color.FromUInt32(0xff000000u | (uint)color));
}
