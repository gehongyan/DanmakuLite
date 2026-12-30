using System.Windows.Media.TextFormatting;

namespace DanmakuLite.Controls;

// 每个可见项只保留当前绘图。格式化器在 UI 线程内复用，TextLine 和换行状态在本次排版后释放。
internal sealed class ChatTextDrawing
{
    [ThreadStatic] private static TextFormatter? _ideal;
    [ThreadStatic] private static TextFormatter? _display;
    private readonly DrawingGroup _content = new();

    internal double FirstHeight { get; private set; }
    internal string Text { get; private set; } = "";

    internal Size Format(ChatTextSource source, ChatRunProperties body, double indent, double badgeHeight,
        double width, TextFormattingMode mode)
    {
        TextFormatter formatter = mode == TextFormattingMode.Display
            ? _display ??= TextFormatter.Create(TextFormattingMode.Display)
            : _ideal ??= TextFormatter.Create(TextFormattingMode.Ideal);
        ChatParagraph paragraph = new(body, indent);
        Text = source.Text;
        int offset = 0;
        double y = 0;
        double right = indent;
        TextLineBreak? previous = null;
        using DrawingContext drawing = _content.Open();
        try
        {
            do
            {
                using TextLine line = formatter.FormatLine(source, offset, width, paragraph, previous);
                if (line.Length < 1)
                {
                    throw new InvalidOperationException("文字排版未向前移动。");
                }

                // 标签后只够放下部分昵称时，整段从下一行开始。比整行还长的昵称仍由排版器折行。
                if (paragraph.IsFirst && indent > 0 && line.Length < source.SenderLength)
                {
                    FirstHeight = y = badgeHeight;
                    paragraph.IsFirst = false;
                    continue;
                }

                double height = line.Height;
                if (paragraph.IsFirst)
                {
                    FirstHeight = height = Math.Max(badgeHeight, line.Height);
                }

                line.Draw(drawing, new Point(0, y + (height - line.Height) / 2), InvertAxes.None);
                right = Math.Max(right, line.Start + line.WidthIncludingTrailingWhitespace);
                y += height;
                offset += line.Length;
                paragraph.IsFirst = false;
                previous?.Dispose();
                previous = null;
                if (offset < Text.Length)
                {
                    previous = line.GetTextLineBreak();
                }
            }
            while (offset < Text.Length);
        }
        finally
        {
            previous?.Dispose();
        }
        return new Size(Math.Min(right, width), y);
    }

    internal void Draw(DrawingContext context) => context.DrawDrawing(_content);
}
