using System.Globalization;
using System.Windows.Media.TextFormatting;

namespace DanmakuLite.Controls;

internal sealed class ChatRunProperties : TextRunProperties
{
    internal ChatRunProperties(Typeface face, double size, Brush foreground, double pixelsPerDip, CultureInfo culture)
    {
        Typeface = face;
        FontRenderingEmSize = size;
        ForegroundBrush = foreground;
        PixelsPerDip = pixelsPerDip;
        CultureInfo = culture;
    }

    public override Typeface Typeface { get; }
    public override double FontRenderingEmSize { get; }
    public override double FontHintingEmSize => FontRenderingEmSize;
    public override Brush ForegroundBrush { get; }
    public override CultureInfo CultureInfo { get; }
    public override Brush? BackgroundBrush => null;
    public override TextDecorationCollection? TextDecorations => null;
    public override TextEffectCollection? TextEffects => null;
}
