using DanmakuLite.Models.Settings;
using DanmakuLite.Models;

namespace DanmakuLite.Views;

public partial class ColorField
{
    public ColorField() => InitializeComponent();

    internal event Action? Edited;

    internal Color? Value => ThemeColors.Parse(HexCode.Text);

    internal void LoadCode(string? hex) => HexCode.Text = hex ?? "";

    private void CodeChanged(object sender, TextChangedEventArgs e)
    {
        if (Swatch == null) return;
        Swatch.Background = Value is { } color ? new SolidColorBrush(color) : Brushes.Transparent;
        Edited?.Invoke();
    }

    private void ChooseClick(object sender, RoutedEventArgs e)
    {
        var current = Value ?? Colors.White;
        using var dialog = new System.Windows.Forms.ColorDialog
        {
            FullOpen = true,
            Color = System.Drawing.Color.FromArgb(current.R, current.G, current.B)
        };
        if (dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK)
            LoadCode(ThemeColors.Hex(Color.FromRgb(dialog.Color.R, dialog.Color.G, dialog.Color.B)));
    }
}
