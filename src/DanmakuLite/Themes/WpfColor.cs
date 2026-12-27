using DanmakuLite.Models.Settings;

namespace DanmakuLite.Themes;

internal static class WpfColor
{
    internal static Color? Parse(string? value) => ThemeColors.Parse(value) is uint rgb
        ? Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb)
        : null;

    internal static string Hex(Color color) => ThemeColors.Hex(color.R, color.G, color.B);
}
