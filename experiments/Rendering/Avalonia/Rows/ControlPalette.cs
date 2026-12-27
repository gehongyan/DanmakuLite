using Avalonia.Media;
using Avalonia.Media.Immutable;

namespace RenderLab.AvaloniaApp;

// 对应浮幕 Themes/Controls.xaml 的暗色默认值。
internal static class ControlPalette
{
    internal static readonly IBrush Ink = BrushFor(RowTone.Ink);
    internal static readonly IBrush Muted = BrushFor(RowTone.Muted);
    internal static readonly IBrush Mint = BrushFor(RowTone.Mint);
    internal static readonly IBrush AccentPanel = BrushFor(RowTone.AccentPanel);
    internal static readonly IBrush MedalFill = BrushFor(RowTone.MedalFill);
    internal static readonly IBrush MedalInk = BrushFor(RowTone.MedalInk);
    internal static readonly IBrush LevelFill = BrushFor(RowTone.MedalLevel);
    internal static readonly IBrush Gold = BrushFor(RowTone.Gold);
    internal static readonly IBrush OnGold = BrushFor(RowTone.OnGold);
    internal static readonly IBrush GoldPanel = BrushFor(RowTone.GoldPanel);
    internal static readonly IBrush GoldLine = BrushFor(RowTone.GoldLine);

    private static ImmutableSolidColorBrush BrushFor(RowTone color) => new((uint)color);
}
