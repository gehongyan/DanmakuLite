using Avalonia.Automation;
using Avalonia.Controls.Primitives;
using DanmakuLite.Themes;

namespace DanmakuLite.Desktop.Views.Settings;

internal sealed class ColorEditor
{
    private static readonly string[] Labels = ["窗口背景", "前景文字", "次要文字", "强调色与礼物", "SC 与等级"];
    private readonly SegmentPicker _modes;
    private readonly ColorField[] _fields;
    private readonly ColorSample _sample = new();
    private readonly TextBlock _hint = Ui.Text("", "subtle", true);
    private readonly UniformGrid _presets = new() { Columns = 6, Margin = new Thickness(-3, 10) };
    private readonly Button _reset;
    private readonly Sheet _dialog;
    private Color[] _defaults = [];
    private bool _light;
    private bool _loading;

    internal ThemeColors Dark { get; private set; }
    internal ThemeColors Light { get; private set; }

    internal ColorEditor(bool light, ThemeColors darkColors, ThemeColors lightColors)
    {
        Dark = darkColors;
        Light = lightColors;
        _modes = new SegmentPicker(["深色", "浅色"], light ? 1 : 0, index => Switch(index == 1), 31);
        _fields = Labels.Select(label => new ColorField(label, () => Validate())).ToArray();
        _reset = Ui.Button("还原当前配色", () => Load(ThemeColors.Default), "link");
        StackPanel fields = Ui.Stack(0, _fields);
        fields.Margin = new Thickness(0, 10, 0, 6);
        StackPanel content = Ui.Stack(0, _modes, _presets, _sample, fields, _hint);
        _dialog = new Sheet("浮幕 · 自定义配色", content, "保存", _reset)
        {
            Width = 476,
            MinWidth = 404,
            MinHeight = 310,
            MaxHeight = 584,
            Validate = Validate
        };
        Switch(light);
    }

    internal Task<bool> EditAsync(Window owner) => _dialog.ShowDialog<bool>(owner);

    private void Switch(bool light)
    {
        _light = light;
        Palette defaults = Palette.Preview(light, ThemeColors.Default);
        defaults.Publish(_dialog.Resources);
        _defaults = ColorsOf(defaults);
        _presets.Children.Clear();
        foreach (ColorPreset preset in ColorPreset.All)
        {
            ThemeColors colors = preset.For(light);
            Palette palette = Palette.Preview(light, colors);
            Button option = Ui.Button(preset.Name, () => Load(colors));
            option.Tag = colors;
            option.HorizontalAlignment = option.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            option.Margin = new Thickness(2, 0);
            option.Padding = new Thickness(4, 5, 4, 3);
            AutomationProperties.SetName(option, preset.Name);
            Border swatch = new()
            {
                BorderThickness = new Thickness(1),
                BorderBrush = defaults.Line,
                Height = 16,
                Child = Ui.Row("*,*,*",
                    new Border { Background = palette.Surface },
                    new Border { Background = palette.Mint },
                    new Border { Background = palette.Gold })
            };
            TextBlock label = Ui.Text(preset.Name);
            label.HorizontalAlignment = HorizontalAlignment.Center;
            option.Content = Ui.Stack(4, swatch, label);
            _presets.Children.Add(option);
        }
        Load(light ? Light : Dark);
    }

    private void Load(ThemeColors colors)
    {
        _loading = true;
        Color[] values = ColorsOf(Palette.Preview(_light, colors));
        for (int i = 0; i < _fields.Length; i++)
        {
            _fields[i].SetColor(values[i]);
        }
        _loading = false;
        Validate();
    }

    private string? Validate()
    {
        if (_loading)
        {
            return null;
        }

        string?[] values = new string?[_fields.Length];
        for (int i = 0; i < _fields.Length; i++)
        {
            if (_fields[i].Rgb is not { } rgb)
            {
                _dialog.CanAccept = _modes.IsEnabled = false;
                _reset.IsEnabled = true;
                _hint.Text = $"请为「{_fields[i].Label}」输入 6 位十六进制颜色，例如 #7CEACB。";
                return _hint.Text;
            }
            if ((_defaults[i].ToUInt32() & 0xFFFFFF) != rgb)
            {
                values[i] = $"#{rgb:X6}";
            }
        }
        _dialog.CanAccept = _modes.IsEnabled = true;
        ThemeColors colors = new(values[0], values[1], values[2], values[3], values[4]);
        if (_light)
        {
            Light = colors;
        }
        else
        {
            Dark = colors;
        }
        Preview(colors);
        return null;
    }

    private void Preview(ThemeColors colors)
    {
        _reset.IsEnabled = colors != ThemeColors.Default;
        Palette palette = Palette.Preview(_light, colors);
        palette.Publish(_sample.Resources);
        foreach (Button button in _presets.Children.Cast<Button>())
        {
            button.Classes.Set("soft", !Equals(button.Tag, colors));
            button.Classes.Set("active", Equals(button.Tag, colors));
        }

        Color[] values = ColorsOf(palette);
        double surface = Palette.Luminance(values[0]) + 0.05;
        for (int i = 1; i < values.Length; i++)
        {
            double text = Palette.Luminance(values[i]) + 0.05;
            if (Math.Max(text, surface) / Math.Min(text, surface) < 3)
            {
                _hint.Text = $"「{Labels[i]}」与背景较接近，文字可能看不清。";
                return;
            }
        }
        _hint.Text = "点击色块选色，也可以输入色值。深色和浅色分别保存。";
    }

    private static Color[] ColorsOf(Palette p) =>
        [p.Surface.Color, p.Ink.Color, p.Muted.Color, p.Mint.Color, p.Gold.Color];
}
