using Avalonia.Media.Immutable;
using Avalonia.Styling;

namespace DanmakuLite.Desktop.Themes;

// 文字布局直接保留不可变画刷。主题变化时统一更换，追加消息时不再解析色值。
internal sealed class Palette
{
    private Palette(bool light, ThemeColors colors)
    {
        Light = light;
        Colors = colors;
        Surface = Brush(colors.Background, light ? 0xF8FBFF : 0x121F30);
        Ink = Brush(colors.Foreground, light ? 0x101B27 : 0xFFFFFF);
        Muted = Brush(colors.Secondary, light ? 0x35495B : 0xE0EAF4);
        Mint = Brush(colors.Accent, light ? 0x006B59 : 0x7CEACB);
        Gold = Brush(colors.Highlight, light ? 0x804900 : 0xFFDA93);
        OnMint = Contrast(Mint);
        OnGold = Contrast(Gold);
        Medal = Brush(null, light ? 0xD2E4FF : 0x27466E);
        MedalInk = Brush(null, light ? 0x264B81 : 0xD2E7FF);
        Input = Fade(Ink, 17);
        Line = Fade(Ink, 32);
        AccentPanel = Fade(Mint, 35);
        GoldPanel = Fade(Gold, 25);
        GoldLine = Fade(Gold, 120);
        PendingPanel = Fade(colors.Highlight == null ? Brush(null, 0xFFB338) : Gold, light ? 74 : 56);
    }

    internal static Palette Current { get; private set; } = new(false, ThemeColors.Default);

    internal bool Light { get; }
    internal ThemeColors Colors { get; }
    internal ISolidColorBrush Surface { get; }
    internal ISolidColorBrush Ink { get; }
    internal ISolidColorBrush Muted { get; }
    internal ISolidColorBrush Mint { get; }
    internal ISolidColorBrush OnMint { get; }
    internal ISolidColorBrush Gold { get; }
    internal ISolidColorBrush OnGold { get; }
    internal ISolidColorBrush Medal { get; }
    internal ISolidColorBrush MedalInk { get; }
    internal ISolidColorBrush Input { get; }
    internal ISolidColorBrush Line { get; }
    internal ISolidColorBrush AccentPanel { get; }
    internal ISolidColorBrush GoldPanel { get; }
    internal ISolidColorBrush GoldLine { get; }
    internal ISolidColorBrush PendingPanel { get; }

    internal static Palette Preview(bool light, ThemeColors colors) => new(light, colors);

    internal static void SetTextRendering(Visual target)
    {
        TextOptions.SetTextRenderingMode(target, TextRenderingMode.Antialias);
        TextOptions.SetTextHintingMode(target, TextHintingMode.Light);
    }

    internal static bool Apply(Application app, AppSettings settings, bool light)
    {
        ThemeColors colors = light ? settings.LightColors : settings.DarkColors;
        if (Current.Light == light && Current.Colors == colors && app.Resources.ContainsKey("Ink"))
        {
            return false;
        }

        Palette p = Current = new Palette(light, colors);
        app.RequestedThemeVariant = light ? ThemeVariant.Light : ThemeVariant.Dark;
        app.Resources["Ink"] = p.Ink;
        app.Resources["Muted"] = p.Muted;
        app.Resources["Subtle"] = Fade(p.Muted, 195);
        app.Resources["Mint"] = p.Mint;
        app.Resources["OnMint"] = p.OnMint;
        app.Resources["Gold"] = p.Gold;
        app.Resources["OnGold"] = p.OnGold;
        app.Resources["Surface"] = p.Surface;
        app.Resources["Input"] = p.Input;
        app.Resources["Line"] = p.Line;
        app.Resources["FrameLine"] = Fade(p.Ink, 56);
        app.Resources["AccentPanel"] = p.AccentPanel;
        app.Resources["GoldPanel"] = p.GoldPanel;
        app.Resources["Danger"] = Brush(null, light ? 0x9C2838 : 0xFFA6AD);
        app.Resources["SystemAccentColor"] = p.Mint.Color;
        return true;
    }

    internal static ISolidColorBrush Fade(ISolidColorBrush brush, int alpha)
    {
        Color c = brush.Color;
        return new ImmutableSolidColorBrush(Color.FromArgb((byte)Math.Clamp(alpha, 0, 255), c.R, c.G, c.B));
    }

    internal static ISolidColorBrush Contrast(ISolidColorBrush brush)
    {
        Color c = brush.Color;
        double luminance = 0.2126 * Linear(c.R) + 0.7152 * Linear(c.G) + 0.0722 * Linear(c.B);
        return luminance > 0.20 ? Brush(null, 0x10212B) : Brushes.White;
    }

    private static double Linear(byte channel)
    {
        double value = channel / 255d;
        return value <= 0.04045 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
    }

    internal static ISolidColorBrush Brush(string? custom, int fallback)
    {
        uint rgb = ThemeColors.Parse(custom) ?? (uint)fallback;
        return new ImmutableSolidColorBrush(Color.FromUInt32(0xFF000000u | rgb));
    }
}
