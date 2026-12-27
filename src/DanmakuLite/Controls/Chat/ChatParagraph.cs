using System.Windows.Media.TextFormatting;

namespace DanmakuLite.Controls;

// 第一行在灯牌右侧开始，后续行使用全部可用宽度。
internal sealed class ChatParagraph(TextRunProperties body, double indent) : TextParagraphProperties
{
    internal bool IsFirst { get; set; } = true;
    public override FlowDirection FlowDirection => FlowDirection.LeftToRight;
    public override TextAlignment TextAlignment => TextAlignment.Left;
    public override TextWrapping TextWrapping => TextWrapping.Wrap;
    public override double LineHeight => 0;
    public override bool FirstLineInParagraph => IsFirst;
    public override TextRunProperties DefaultTextRunProperties => body;
    public override TextMarkerProperties? TextMarkerProperties => null;
    public override double Indent => IsFirst ? indent : 0;
}
