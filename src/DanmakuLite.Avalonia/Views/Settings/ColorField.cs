using Avalonia.Automation;
using DanmakuLite.Desktop.Interop;

namespace DanmakuLite.Desktop.Views.Settings;

internal sealed class ColorField : Grid
{
    private readonly TextBox _edit = new()
    {
        FontFamily = new FontFamily("Consolas, monospace"),
        FontSize = 14,
        Padding = new Thickness(6, 0),
        VerticalContentAlignment = VerticalAlignment.Center,
        Classes = { "bare" }
    };
    private readonly Border _swatch = new()
    {
        CornerRadius = new CornerRadius(6),
        BorderThickness = new Thickness(1)
    };

    internal string Label { get; }
    internal uint? Rgb => ThemeColors.Parse(_edit.Text);

    static ColorField()
    {
        HeightProperty.OverrideDefaultValue<ColorField>(40);
    }

    internal ColorField(string label, Action changed)
    {
        Label = label;
        ColumnDefinitions = new ColumnDefinitions("102,*,100");
        _swatch.Bind(Border.BorderBrushProperty, _swatch.GetResourceObservable("FrameLine"));
        Button choose = Ui.Button(label, Choose);
        choose.Content = _swatch;
        choose.Height = 30;
        choose.Padding = new Thickness(0);
        choose.Margin = new Thickness(0, 0, 10, 0);
        choose.HorizontalAlignment = choose.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        choose.VerticalContentAlignment = VerticalAlignment.Stretch;
        ToolTip.SetTip(choose, "选择颜色");
        AutomationProperties.SetName(choose, label);
        AutomationProperties.SetName(_edit, label);
        InputMethod.SetIsInputMethodEnabled(_edit, false);
        Border code = new() { Height = 30, Classes = { "field" }, Child = _edit };
        Grid.SetColumn(choose, 1);
        Grid.SetColumn(code, 2);
        Children.AddRange([Ui.Text(label), choose, code]);
        _edit.TextChanging += (_, _) =>
        {
            _swatch.Background = Rgb is { } rgb
                ? new SolidColorBrush(Color.FromUInt32(0xFF000000 | rgb)) : Brushes.Transparent;
            changed();
        };
    }

    internal void SetColor(Color value) => _edit.Text = ThemeColors.Hex(value.R, value.G, value.B);

    private void Choose()
    {
        Color start = Rgb is { } rgb ? Color.FromUInt32(0xFF000000 | rgb) : Colors.White;
        if (TopLevel.GetTopLevel(this) is Window window && ColorDialog.Choose(window, start) is { } value)
        {
            SetColor(value);
        }
    }
}
