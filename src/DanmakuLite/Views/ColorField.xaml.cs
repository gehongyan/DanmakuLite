using DanmakuLite.Models.Settings;
using DanmakuLite.Themes;

namespace DanmakuLite.Views;

/// <summary>支持输入十六进制颜色或通过系统对话框选色。</summary>
public partial class ColorField
{
    /// <summary>创建带预览色块的颜色输入框。</summary>
    public ColorField() => InitializeComponent();

    internal event Action? Edited;

    internal Color? Value { get; private set; }

    internal void LoadCode(string? hex) => HexCode.Text = hex ?? "";

    private void CodeChanged(object sender, TextChangedEventArgs e)
    {
        if (sender is not TextBox input)
        {
            return;
        }

        Value = WpfColor.Parse(input.Text);
        if (Swatch == null)
        {
            return;
        }

        Swatch.Background = Value is { } color ? new SolidColorBrush(color) : Brushes.Transparent;
        Edited?.Invoke();
    }

    private void ChooseClick(object sender, RoutedEventArgs e)
    {
        Color current = Value ?? Colors.White;
        using System.Windows.Forms.ColorDialog dialog = new();
        dialog.FullOpen = true;
        dialog.Color = System.Drawing.Color.FromArgb(current.R, current.G, current.B);
        if (dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK)
        {
            LoadCode(WpfColor.Hex(Color.FromRgb(dialog.Color.R, dialog.Color.G, dialog.Color.B)));
        }
    }
}
