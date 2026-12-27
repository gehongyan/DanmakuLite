using System.Globalization;

namespace DanmakuLite.Models.Settings;

// 未覆盖的颜色继续取主题资源。透明度单独设置，不接受带 Alpha 的色值。
internal sealed record ThemeColors(string? Background = null, string? Foreground = null,
    string? Secondary = null, string? Accent = null, string? Highlight = null)
{
    internal static ThemeColors Default { get; } = new();

    internal static Color? Parse(string? value)
    {
        if (value == null)
        {
            return null;
        }

        ReadOnlySpan<char> hex = value.AsSpan().Trim();
        if (hex.StartsWith('#'))
        {
            hex = hex[1..];
        }

        if (hex.Length != 6
            || !uint.TryParse(hex, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out uint rgb))
        {
            return null;
        }

        return Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
    }

    internal static string Hex(Color color) => $"#{color.R:X2}{color.G:X2}{color.B:X2}";
}
