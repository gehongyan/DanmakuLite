using System.Windows.Automation;

namespace DanmakuLite.Controls;

internal sealed class StatisticsPanel : WrapPanel
{
    internal const double RowHeight = 18;
    internal string Text { get; private set; } = "";
    internal ContextMenu RankMenu { get; } = new();

    public StatisticsPanel() => ItemHeight = RowHeight;

    internal void SetFields((LiveEventKind Kind, string Text)[] fields)
    {
        // 每项独占一个文本块，让标签和数值一起换行。高频计数变化时复用现有控件。
        if (Children.Count > fields.Length)
        {
            Children.RemoveRange(fields.Length, Children.Count - fields.Length);
        }

        for (int i = 0; i < fields.Length; i++)
        {
            if (i == Children.Count)
            {
                Children.Add(new TextBlock
                {
                    Margin = new Thickness(0, 0, 12, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                    TextWrapping = TextWrapping.NoWrap,
                    TextTrimming = TextTrimming.CharacterEllipsis
                });
            }

            TextBlock cell = (TextBlock)Children[i];
            (LiveEventKind kind, string? text) = fields[i];
            ContextMenu? menu = kind == LiveEventKind.Rank ? RankMenu : null;
            if (cell.ContextMenu != menu)
            {
                cell.ContextMenu = menu;
            }

            if (cell.Text == text)
            {
                continue;
            }

            cell.Text = text;
            cell.ToolTip = text;
        }
        Text = string.Join("  ·  ", fields.Select(field => field.Text));
        AutomationProperties.SetName(this, Text.Length == 0 ? "直播间统计" : $"直播间统计，{Text}");
    }
}
