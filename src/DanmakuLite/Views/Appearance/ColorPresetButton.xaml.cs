using DanmakuLite.Models.Settings;
using DanmakuLite.Themes;

namespace DanmakuLite.Views.Appearance;

internal partial class ColorPresetButton
{
    internal ThemeColors Colors { get; }

    internal ColorPresetButton(string name, ThemeColors colors, ThemeColors defaults)
    {
        InitializeComponent();
        Colors = colors;
        Label.Text = name;
        Surface.Background = Swatch(colors.Background, defaults.Background);
        Accent.Background = Swatch(colors.Accent, defaults.Accent);
        Highlight.Background = Swatch(colors.Highlight, defaults.Highlight);
    }

    private static SolidColorBrush Swatch(string? code, string? fallback)
    {
        Color? parsed = WpfColor.Parse(code) ?? WpfColor.Parse(fallback);
        return parsed is { } color ? new SolidColorBrush(color) : Brushes.Transparent;
    }
}
