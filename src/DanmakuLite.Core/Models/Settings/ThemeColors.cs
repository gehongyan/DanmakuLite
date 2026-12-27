using System.Globalization;

namespace DanmakuLite.Models.Settings;

// 保存 RGB，透明度独立设置。窗口后端各自转换到对应的颜色和画刷。
internal sealed record ThemeColors(string? Background = null, string? Foreground = null,
    string? Secondary = null, string? Accent = null, string? Highlight = null)
{
    internal static ThemeColors Default { get; } = new();

    internal static uint? Parse(string? value)
    {
        ReadOnlySpan<char> hex = value.AsSpan().Trim();
        if (hex.StartsWith('#'))
        {
            hex = hex[1..];
        }
        return hex.Length == 6 && uint.TryParse(hex, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture,
            out uint rgb) ? rgb : null;
    }

    internal static string Hex(byte red, byte green, byte blue) => $"#{red:X2}{green:X2}{blue:X2}";
}
