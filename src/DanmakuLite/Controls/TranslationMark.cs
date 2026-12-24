using System.Windows.Automation;

namespace DanmakuLite.Controls;

public sealed class TranslationMark : Grid
{
    public TranslationMark()
    {
        Width = 18;
        Height = 16;
        VerticalAlignment = VerticalAlignment.Center;
        AutomationProperties.SetName(this, "译文");
        Children.Add(Glyph("文", HorizontalAlignment.Left, VerticalAlignment.Top));
        Children.Add(Glyph("A", HorizontalAlignment.Right, VerticalAlignment.Bottom));
    }

    private static TextBlock Glyph(string value, HorizontalAlignment horizontal, VerticalAlignment vertical)
    {
        var text = new TextBlock
        {
            Text = value, FontSize = 10, FontWeight = FontWeights.SemiBold,
            FontFamily = new FontFamily("Segoe UI, Microsoft YaHei UI"),
            HorizontalAlignment = horizontal, VerticalAlignment = vertical
        };
        text.SetResourceReference(TextBlock.ForegroundProperty, "Mint");
        return text;
    }
}
