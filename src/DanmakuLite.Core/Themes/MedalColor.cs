using System.Globalization;

namespace DanmakuLite.Themes;

// 平台返回 CSS 的 RGBA 顺序，两端的画刷都使用 ARGB。
internal static class MedalColor
{
    internal static uint? Parse(string? value)
    {
        if (value is not { Length: 7 or 9 } || value[0] != '#'
            || !uint.TryParse(
                value.AsSpan(1),
                NumberStyles.AllowHexSpecifier,
                CultureInfo.InvariantCulture,
                out uint rgba))
        {
            return null;
        }

        if (value.Length == 7)
        {
            rgba = (rgba << 8) | 255;
        }

        return (rgba << 24) | (rgba >> 8);
    }
}
