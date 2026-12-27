using Avalonia.Controls.Primitives;
using DanmakuLite.Themes;

namespace DanmakuLite.Desktop.Views.Settings;

internal sealed class ColorEditor
{
    private readonly bool _light;
    private readonly StackPanel _content = Ui.Stack(9);
    private readonly TextBox[] _edits = new TextBox[5];
    private readonly Border[] _swatches = new Border[5];
    private readonly Border _preview = new() { CornerRadius = new CornerRadius(8), Padding = new Thickness(12) };
    private readonly TextBlock _name = Ui.Text("晴川");
    private readonly TextBlock _body = Ui.Text("耳机戴好了，继续听～");
    private readonly TextBlock _caption = Ui.Text("直播间预览", "subtle");
    private readonly TextBlock _highlight = Ui.Text("待处理 3");

    internal ThemeColors Colors { get; private set; }

    internal ColorEditor(bool light, ThemeColors initial)
    {
        _light = light;
        Colors = initial;
        UniformGrid choices = new() { Columns = 3 };
        foreach (ColorPreset preset in ColorPreset.All)
        {
            Button option = Ui.Button(preset.Name, () => Select(preset.For(light)), "soft");
            option.HorizontalAlignment = HorizontalAlignment.Stretch;
            option.Margin = new Thickness(2);
            choices.Children.Add(option);
        }
        _content.Children.Add(choices);
        _preview.Child = Ui.Stack(5, Ui.Row("*,Auto", _caption, _highlight), Ui.Inline(7, _name, _body));
        _content.Children.Add(_preview);
        string[] labels = ["背景色", "前景色", "次要文字", "强调色", "高亮色"];
        for (int i = 0; i < labels.Length; i++)
        {
            TextBox edit = new() { MaxLength = 7, PlaceholderText = "默认", Width = 124 };
            Border swatch = new() { Width = 26, Height = 22, CornerRadius = new CornerRadius(5) };
            _content.Children.Add(Fields.Line(labels[i], Ui.Inline(12, swatch, edit)));
            _edits[i] = edit;
            _swatches[i] = swatch;
        }
        foreach (TextBox edit in _edits)
        {
            edit.TextChanged += (_, _) => Preview();
        }
        _content.Children.Add(Ui.Text("填写六位 RGB 色值，如 #7CEACB。留空使用默认颜色。", "subtle", true));
        Select(initial);
    }

    internal Task<bool> EditAsync(Window owner)
    {
        Sheet dialog = new(_light ? "浅色配色" : "深色配色", _content, "应用", 358) { Validate = Validate };
        return dialog.ShowDialog<bool>(owner);
    }

    private void Select(ThemeColors preset)
    {
        _edits[0].Text = preset.Background;
        _edits[1].Text = preset.Foreground;
        _edits[2].Text = preset.Secondary;
        _edits[3].Text = preset.Accent;
        _edits[4].Text = preset.Highlight;
        Preview();
    }

    private void Preview()
    {
        Palette palette = Palette.Preview(_light, Read());
        _swatches[0].Background = _preview.Background = palette.Surface;
        _swatches[1].Background = _body.Foreground = palette.Ink;
        _swatches[2].Background = _caption.Foreground = palette.Muted;
        _swatches[3].Background = _name.Foreground = palette.Mint;
        _swatches[4].Background = _highlight.Foreground = palette.Gold;
    }

    private ThemeColors Read()
    {
        string? Hex(int i) => ThemeColors.Parse(_edits[i].Text) is { } value ? $"#{value:X6}" : null;
        return new ThemeColors(Hex(0), Hex(1), Hex(2), Hex(3), Hex(4));
    }

    private string? Validate()
    {
        foreach (TextBox box in _edits)
        {
            if (!string.IsNullOrWhiteSpace(box.Text) && ThemeColors.Parse(box.Text) == null)
            {
                box.Focus();
                return "请使用六位 RGB 色值";
            }
        }
        Colors = Read();
        return null;
    }
}
