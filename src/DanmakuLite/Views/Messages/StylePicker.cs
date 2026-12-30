using System.Windows.Automation;
using DanmakuLite.Presentation;
using DanmakuLite.Services.Rooms;

namespace DanmakuLite.Views.Messages;

internal sealed class StylePicker : ScrollViewer
{
    private readonly StyleSelection _styles;
    internal StackPanel Options { get; } = new() { Margin = new Thickness(2, 0, 2, 3) };

    internal StylePicker(StyleSelection styles)
    {
        _styles = styles;
        Content = Options;
        MaxHeight = 342;
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
    }

    internal void Refresh()
    {
        Options.Children.Clear();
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
                Button button = Choice(mode, current);
                button.Width = 86;
                button.Margin = new Thickness(0, 0, 6, 0);
                button.Content = mode.Enabled ? mode.Name : $"{mode.Name} · 锁定";
                button.Click += (_, _) => _ = _styles.SetModeAsync(mode.Value);
                modes.Children.Add(button);
            }
            Options.Children.Add(modes);
        }

        if (options.Colors.Count > 0)
        {
            Heading("弹幕颜色");
        }
        foreach (IGrouping<string, DanmakuOption> group in options.Colors.GroupBy(item => item.Group))
        {
            DockPanel row = new() { Margin = new Thickness(0, 3, 0, 3) };
            if (group.Key.Length != 0)
            {
                TextBlock label = new()
                {
                    Text = group.Key,
                    Width = 39,
                    TextWrapping = TextWrapping.Wrap,
                    FontSize = 12
                };
                label.SetResourceReference(ForegroundProperty, "Muted");
                label.Margin = new Thickness(0, 7, 0, 0);
                row.Children.Add(label);
            }

            WrapPanel colors = new();
            foreach (DanmakuOption color in group)
            {
                bool current = color.Value == _styles.Current.Color;
                Button button = Choice(color, current);
                button.Padding = default;
                button.Width = button.Height = 30;
                button.Content = Chip(color, current);
                button.Click += (_, _) => _ = _styles.SetColorAsync(color.Value);
                colors.Children.Add(button);
            }
            row.Children.Add(colors);
            Options.Children.Add(row);
        }
    }

    private void Heading(string title) => Options.Children.Add(new TextBlock
    {
        Text = title,
        FontWeight = FontWeights.SemiBold,
        Margin = new Thickness(0, Options.Children.Count == 0 ? 2 : 13, 0, 6)
    });

    private Button Choice(DanmakuOption item, bool current)
    {
        Button button = new() { IsEnabled = item.Enabled && !_styles.Busy };
        Select(button, current);
        string hint = ComposerPanelModel.Hint(item, current);
        button.ToolTip = hint;
        ToolTipService.SetShowOnDisabled(button, true);
        AutomationProperties.SetName(button, hint);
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
        circle.SetResourceReference(Border.BorderBrushProperty, "FrameLine");
        if (!color.Enabled || current)
        {
            circle.Child = new TextBlock
            {
                Text = color.Enabled ? "\uE73E" : "\uE72E",
                Foreground = ComposerPanelModel.DarkInk(color.Value) ? Brushes.Black : Brushes.White,
                FontSize = 12,
                FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
        }
        return circle;
    }

    internal static SolidColorBrush Swatch(int color) =>
        new(Color.FromRgb((byte)(color >> 16), (byte)(color >> 8), (byte)color));

    private static void Select(Button button, bool active)
    {
        button.SetResourceReference(ForegroundProperty, active ? "Mint" : "Muted");
        if (active)
        {
            button.SetResourceReference(BackgroundProperty, "AccentPanel");
        }
        else
        {
            button.ClearValue(BackgroundProperty);
        }
    }
}
