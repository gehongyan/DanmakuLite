using System.Windows.Automation;

namespace DanmakuLite.Controls;

/// <summary>用于区分原文与译文的行内标记。</summary>
public sealed class TranslationMark : Grid
{
    /// <summary>创建使用当前主题强调色的译文标记。</summary>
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
        TextBlock text = new()
        {
            Text = value,
            FontSize = 10,
            FontWeight = FontWeights.SemiBold,
            FontFamily = new FontFamily("Segoe UI, Microsoft YaHei UI"),
            HorizontalAlignment = horizontal,
            VerticalAlignment = vertical
        };
        text.SetResourceReference(TextBlock.ForegroundProperty, "Mint");
        return text;
    }
}
