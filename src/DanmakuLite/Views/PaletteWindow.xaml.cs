using DanmakuLite.Models.Settings;
using System.Windows.Automation;
using DanmakuLite.Models;
using DanmakuLite.Themes;

namespace DanmakuLite.Views;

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
        foreach (ColorField field in ColorFields.Children) field.Edited += ReadFields;
        LoadMode(light);
    }

    private void ModeClick(object sender, RoutedEventArgs e)
    {
        bool light = ReferenceEquals(sender, Light);
        if (_light != light) LoadMode(light);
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
        foreach (var preset in ColorPreset.All)
        {
            var colors = preset.For(light);
            var strip = new System.Windows.Controls.Primitives.UniformGrid { Columns = 3, Height = 14 };
            foreach (var code in new[] { colors.Background ?? _defaults.Background,
                colors.Accent ?? _defaults.Accent, colors.Highlight ?? _defaults.Highlight })
                strip.Children.Add(new Border { Background = new SolidColorBrush(ThemeColors.Parse(code)!.Value) });
            var button = new Button
            {
                Tag = colors, Margin = new Thickness(2, 0, 2, 0), Padding = new Thickness(4, 5, 4, 3),
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Content = new StackPanel
                {
                    Children =
                    {
                        new Border { BorderBrush = this.RequireResource<Brush>("Line"), BorderThickness = new Thickness(1), Child = strip },
                        new TextBlock { Text = preset.Name, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 4, 0, 0) }
                    }
                }
            };
            AutomationProperties.SetName(button, preset.Name);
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
        if (_loading) return;
        var invalid = ColorFields.Children.Cast<ColorField>().FirstOrDefault(field => field.Value == null);
        Save.IsEnabled = invalid == null;
        Dark.IsEnabled = Light.IsEnabled = invalid == null;
        if (invalid != null)
        {
            ResetColors.IsEnabled = true;
            Hint.Text = $"请为「{invalid.Tag}」输入 6 位十六进制颜色，例如 #7CEACB。";
            return;
        }

        static string? Override(ColorField field, string? original)
        {
            var code = ThemeColors.Hex(field.Value!.Value);
            return code == original ? null : code;
        }
        var colors = new ThemeColors(Override(WindowColor, _defaults.Background), Override(TextColor, _defaults.Foreground),
            Override(SecondaryColor, _defaults.Secondary), Override(AccentColor, _defaults.Accent),
            Override(HighlightColor, _defaults.Highlight));
        if (_light) LightColors = colors;
        else DarkColors = colors;

        ThemePalette.Apply(Sample, _light, colors);
        Sample.Background = new SolidColorBrush(WindowColor.Value!.Value);
        foreach (Button button in Presets.Children)
            button.SetResourceReference(BackgroundProperty, Equals(button.Tag, colors) ? "AccentPanel" : "Input");
        ResetColors.IsEnabled = colors != ThemeColors.Default;
        double background = ThemePalette.Luminance(WindowColor.Value.Value) + 0.05;
        var lowContrast = ColorFields.Children.Cast<ColorField>().Skip(1).FirstOrDefault(field =>
        {
            double text = ThemePalette.Luminance(field.Value!.Value) + 0.05;
            return Math.Max(text, background) / Math.Min(text, background) < 3;
        });
        Hint.Text = lowContrast == null
            ? "点击色块选色，也可以输入色值。深色和浅色分别保存。"
            : $"「{lowContrast.Tag}」与背景较接近，文字可能看不清。";
    }

    private void ResetClick(object sender, RoutedEventArgs e) => LoadFields(ThemeColors.Default);
    private void SaveClick(object sender, RoutedEventArgs e) => DialogResult = true;
}
