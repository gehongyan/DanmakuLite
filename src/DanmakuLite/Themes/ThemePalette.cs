using System.Collections.ObjectModel;
using DanmakuLite.Models.Settings;

namespace DanmakuLite.Themes;

internal static class ThemePalette
{
    private static readonly Uri LightSource = new(
        $"/{typeof(ThemePalette).Assembly.GetName().Name};component/Themes/Light.xaml", UriKind.Relative);
    private static readonly object PaletteKey = new();

    public static Color Background(bool light, ThemeColors? colors = null) =>
        WpfColor.Parse(colors?.Background) ?? (light ? Color.FromRgb(248, 251, 255) : Color.FromRgb(18, 31, 48));

    internal static ThemeColors Defaults(bool light)
    {
        ResourceDictionary resources = light
            ? new ResourceDictionary { Source = LightSource }
            : Application.Current.Resources;
        string BrushColor(string key) => WpfColor.Hex(resources.Require<SolidColorBrush>(key).Color);
        return new(
            WpfColor.Hex(Background(light)),
            BrushColor("Ink"),
            BrushColor("Muted"),
            BrushColor("Mint"),
            BrushColor("Gold"));
    }

    public static void Apply(FrameworkElement target, bool light, ThemeColors? colors = null)
    {
        // 只在配色变化时替换画刷，拖动透明度和字号滑块不重建资源。
        Collection<ResourceDictionary> dictionaries = target.Resources.MergedDictionaries;
        ResourceDictionary? current = dictionaries.FirstOrDefault(d => d.Source == LightSource);
        ResourceDictionary? custom = dictionaries.FirstOrDefault(d => d.Contains(PaletteKey));
        bool switching = (current != null) != light;
        if (!switching && Equals(custom?[PaletteKey] ?? ThemeColors.Default, colors ?? ThemeColors.Default))
        {
            return;
        }

        if (custom != null)
        {
            dictionaries.Remove(custom);
        }

        if (light && current == null)
        {
            dictionaries.Add(new ResourceDictionary { Source = LightSource });
        }
        else if (!light && current != null)
        {
            dictionaries.Remove(current);
        }

        if (colors != null && colors != ThemeColors.Default)
        {
            dictionaries.Add(CreateOverrides(colors, light));
        }
    }

    internal static void ApplyFromOwner(Window target)
    {
        Collection<ResourceDictionary>? resources = target.Owner?.Resources.MergedDictionaries;
        bool light = resources?.Any(d => d.Source == LightSource) == true;
        ThemeColors? colors = resources?.FirstOrDefault(d => d.Contains(PaletteKey))?[PaletteKey] as ThemeColors;
        Apply(target, light, colors);
        target.Background = new SolidColorBrush(Background(light, colors));
    }

    private static ResourceDictionary CreateOverrides(ThemeColors colors, bool light)
    {
        ResourceDictionary result = new()
        { [PaletteKey] = colors };
        void Add(string key, Color color, byte alpha = 255)
        {
            color.A = alpha;
            SolidColorBrush brush = new(color);
            brush.Freeze();
            result[key] = brush;
        }

        if (WpfColor.Parse(colors.Background) is { } background)
        {
            Add("Panel", background, 252);
        }

        if (WpfColor.Parse(colors.Foreground) is { } ink)
        {
            Add("Ink", ink);
            Add("Input", ink, 20);
            Add("MessageHover", ink, 12);
            Add("FrameLine", ink, 70);
            Add("Line", ink, 34);
            Add("Handle", ink, 140);
        }
        if (WpfColor.Parse(colors.Secondary) is { } secondary)
        {
            Add("Muted", secondary);
            Add("InactiveRead", secondary, 190);
        }
        if (WpfColor.Parse(colors.Accent) is { } accent)
        {
            Add("Mint", accent);
            Add("OnMint", ContrastInk(accent));
            Add("AccentPanel", accent, 32);
            Add("PressedPanel", accent, light ? (byte)44 : (byte)55);
            Add("AccentLine", accent, 153);
        }
        if (WpfColor.Parse(colors.Highlight) is { } highlight)
        {
            Add("Gold", highlight);
            Add("PendingPanel", highlight, light ? (byte)44 : (byte)64);
            Add("OnGold", ContrastInk(highlight));
            Add("GoldPanel", highlight, 26);
            Add("GoldLine", highlight, 110);
        }
        return result;
    }

    internal static double Luminance(Color color)
    {
        static double Linear(double value) => value <= 0.04045 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
        return Linear(color.R / 255d) * 0.2126 + Linear(color.G / 255d) * 0.7152 + Linear(color.B / 255d) * 0.0722;
    }

    private static Color ContrastInk(Color color) => Luminance(color) > 0.179 ? Colors.Black : Colors.White;
}
