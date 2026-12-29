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
        bool customAccent = ThemeColors.Parse(colors.Accent).HasValue;
        bool customGold = ThemeColors.Parse(colors.Highlight).HasValue;
        bool customInk = ThemeColors.Parse(colors.Foreground).HasValue;
        OnMint = customAccent ? Contrast(Mint) : Brush(null, light ? 0xFFFFFF : 0x10363A);
        OnGold = customGold ? Contrast(Gold) : Brush(null, light ? 0xFFFFFF : 0x563607);
        Medal = Brush(null, light ? 0xD2E4FF : 0x27466E);
        MedalInk = Brush(null, light ? 0x264B81 : 0xD2E7FF);
        Panel = ThemeColors.Parse(colors.Background).HasValue
            ? Fade(Surface, 252) : Argb(light ? 0xFCF4F9FDu : 0xFC172D40u);
        InactiveRead = ThemeColors.Parse(colors.Secondary).HasValue
            ? Fade(Muted, 190) : Brush(null, light ? 0x5E7381 : 0x9FB7C2);
        Input = customInk ? Fade(Ink, 20) : Argb(light ? 0x100E3350u : 0x16D5E8FFu);
        MessageHover = customInk ? Fade(Ink, 12) : Argb(light ? 0x0C0E3350u : 0x0CD5E8FFu);
        Line = customInk ? Fade(Ink, 34) : Argb(light ? 0x29132E45u : 0x20DEEFFFu);
        FrameLine = customInk ? Fade(Ink, 70) : Argb(light ? 0x40233C51u : 0x52E4F0FFu);
        Handle = customInk ? Fade(Ink, 140) : Argb(light ? 0x8C274458u : 0x8CD3E3F2u);
        AccentPanel = customAccent ? Fade(Mint, 32) : Argb(light ? 0x1A007862u : 0x207CEACBu);
        PressedPanel = customAccent ? Fade(Mint, light ? 44 : 55) : Argb(light ? 0x2C007862u : 0x377CEACBu);
        AccentLine = Fade(Mint, 153);
        GoldPanel = customGold ? Fade(Gold, 26) : Argb(light ? 0x35FFC95Du : 0x624F351Du);
        GoldLine = customGold ? Fade(Gold, 110) : Argb(light ? 0x76935900u : 0x69F2BC6Cu);
        PendingPanel = customGold ? Fade(Gold, light ? 44 : 64) : Argb(light ? 0x52FFC246u : 0x4DF7B745u);
    }

    internal static Palette Current { get; private set; } = new(false, ThemeColors.Default);

    internal bool Light { get; }
    internal ThemeColors Colors { get; }
    internal ISolidColorBrush Surface { get; }
    internal ISolidColorBrush Panel { get; }
    internal ISolidColorBrush InactiveRead { get; }
    internal ISolidColorBrush MessageHover { get; }
    internal ISolidColorBrush FrameLine { get; }
    internal ISolidColorBrush Handle { get; }
    internal ISolidColorBrush AccentLine { get; }
    internal ISolidColorBrush PressedPanel { get; }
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
        app.Resources["Subtle"] = p.Muted;
        app.Resources["InactiveRead"] = p.InactiveRead;
        app.Resources["MedalFill"] = p.Medal;
        app.Resources["MedalInk"] = p.MedalInk;
        app.Resources["Mint"] = p.Mint;
        app.Resources["OnMint"] = p.OnMint;
        app.Resources["Gold"] = p.Gold;
        app.Resources["OnGold"] = p.OnGold;
        app.Resources["Surface"] = p.Surface;
        app.Resources["Input"] = p.Input;
        app.Resources["Line"] = p.Line;
        app.Resources["FrameLine"] = p.FrameLine;
        app.Resources["Panel"] = p.Panel;
        app.Resources["MessageHover"] = p.MessageHover;
        app.Resources["Handle"] = p.Handle;
        app.Resources["PressedPanel"] = p.PressedPanel;
        app.Resources["AccentLine"] = p.AccentLine;
        app.Resources["AccentPanel"] = p.AccentPanel;
        app.Resources["GoldPanel"] = p.GoldPanel;
        app.Resources["GoldLine"] = p.GoldLine;
        app.Resources["PendingPanel"] = p.PendingPanel;
        app.Resources["Danger"] = Brush(null, light ? 0x9C2838 : 0xFFA6AD);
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
        return luminance > 0.179 ? Brushes.Black : Brushes.White;
    }

    private static double Linear(byte channel)
    {
        double value = channel / 255d;
        return value <= 0.04045 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
    }

    private static ISolidColorBrush Argb(uint argb) => new ImmutableSolidColorBrush(Color.FromUInt32(argb));

    internal static ISolidColorBrush Brush(string? custom, int fallback)
    {
        uint rgb = ThemeColors.Parse(custom) ?? (uint)fallback;
        return new ImmutableSolidColorBrush(Color.FromUInt32(0xFF000000u | rgb));
    }
}
