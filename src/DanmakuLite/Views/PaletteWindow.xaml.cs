using DanmakuLite.Models;
using DanmakuLite.Models.Settings;
using DanmakuLite.Themes;
using DanmakuLite.Views.Appearance;

namespace DanmakuLite.Views;

/// <summary>分别编辑深色和浅色主题的颜色，预览期间不改写当前设置。</summary>
public partial class PaletteWindow
{
    private bool _light;
    private bool _loading;
    private ThemeColors _defaults = ThemeColors.Default;
    internal ThemeColors DarkColors { get; private set; }
    internal ThemeColors LightColors { get; private set; }

    internal PaletteWindow(AppSettings settings, bool light)
    {
        InitializeComponent();
        DarkColors = settings.DarkColors;
        LightColors = settings.LightColors;
        foreach (ColorField field in ColorFields.Children)
        {
            field.Edited += ReadFields;
        }

        LoadMode(light);
    }

    private void ModeClick(object sender, RoutedEventArgs e)
    {
        bool light = ReferenceEquals(sender, Light);
        if (_light != light)
        {
            LoadMode(light);
        }
    }

    private void LoadMode(bool light)
    {
        _light = light;
        Light.IsChecked = light;
        Dark.IsChecked = !light;
        ThemePalette.Apply(this, light);
        Background = new SolidColorBrush(ThemePalette.Background(light));
        _defaults = ThemePalette.Defaults(light);
        Presets.Children.Clear();
        foreach (ColorPreset preset in ColorPreset.All)
        {
            ThemeColors colors = preset.For(light);
            ColorPresetButton button = new(preset.Name, colors, _defaults);
            button.Click += (_, _) => LoadFields(colors);
            Presets.Children.Add(button);
        }
        LoadFields(light ? LightColors : DarkColors);
    }

    private void LoadFields(ThemeColors colors)
    {
        _loading = true;
        WindowColor.LoadCode(colors.Background ?? _defaults.Background);
        TextColor.LoadCode(colors.Foreground ?? _defaults.Foreground);
        SecondaryColor.LoadCode(colors.Secondary ?? _defaults.Secondary);
        AccentColor.LoadCode(colors.Accent ?? _defaults.Accent);
        HighlightColor.LoadCode(colors.Highlight ?? _defaults.Highlight);
        _loading = false;
        ReadFields();
    }

    private void ReadFields()
    {
        if (_loading)
        {
            return;
        }

        if (!TryRead(WindowColor, out Color background)
            || !TryRead(TextColor, out Color foreground)
            || !TryRead(SecondaryColor, out Color secondary)
            || !TryRead(AccentColor, out Color accent)
            || !TryRead(HighlightColor, out Color highlight))
        {
            return;
        }

        Save.IsEnabled = Dark.IsEnabled = Light.IsEnabled = true;
        ThemeColors colors = new(
            Override(background, _defaults.Background),
            Override(foreground, _defaults.Foreground),
            Override(secondary, _defaults.Secondary),
            Override(accent, _defaults.Accent),
            Override(highlight, _defaults.Highlight));
        if (_light)
        {
            LightColors = colors;
        }
        else
        {
            DarkColors = colors;
        }

        ShowPreview(colors, background);
    }

    private bool TryRead(ColorField field, out Color value)
    {
        if (field.Value is { } color)
        {
            value = color;
            return true;
        }

        value = default;
        Save.IsEnabled = Dark.IsEnabled = Light.IsEnabled = false;
        ResetColors.IsEnabled = true;
        Hint.Text = $"请为「{field.Tag}」输入 6 位十六进制颜色，例如 #7CEACB。";
        return false;
    }

    private static string? Override(Color value, string? original)
    {
        string code = ThemeColors.Hex(value);
        return code == original ? null : code;
    }

    private void ShowPreview(ThemeColors colors, Color background)
    {
        ThemePalette.Apply(Sample, _light, colors);
        Sample.Background = new SolidColorBrush(background);
        foreach (ColorPresetButton button in Presets.Children)
        {
            string key = button.Colors == colors ? "AccentPanel" : "Input";
            button.SetResourceReference(BackgroundProperty, key);
        }

        ResetColors.IsEnabled = colors != ThemeColors.Default;
        double surface = ThemePalette.Luminance(background) + 0.05;
        foreach (ColorField field in ColorFields.Children)
        {
            if (ReferenceEquals(field, WindowColor) || field.Value is not { } color)
            {
                continue;
            }

            double text = ThemePalette.Luminance(color) + 0.05;
            if (Math.Max(text, surface) / Math.Min(text, surface) >= 3)
            {
                continue;
            }

            Hint.Text = $"「{field.Tag}」与背景较接近，文字可能看不清。";
            return;
        }

        Hint.Text = "点击色块选色，也可以输入色值。深色和浅色分别保存。";
    }

    private void ResetClick(object sender, RoutedEventArgs e) => LoadFields(ThemeColors.Default);
    private void SaveClick(object sender, RoutedEventArgs e) => DialogResult = true;
}
