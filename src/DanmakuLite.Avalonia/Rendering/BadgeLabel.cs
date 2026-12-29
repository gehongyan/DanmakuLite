using Avalonia.Media.TextFormatting;

namespace DanmakuLite.Desktop.Rendering;

// 同一窗口内重复出现的灯牌名、等级和事件标签只需排版一次。引用由可见行和有界的回看缓存持有。
internal sealed class BadgeLabel(TextLayout layout, Action release)
{
    private int _references = 1;

    internal double Height => layout.Height;
    internal double Width => layout.Width;
    internal double Baseline => layout.Baseline;

    internal BadgeLabel Retain()
    {
        _references++;
        return this;
    }

    internal void Draw(DrawingContext context, Point point) => layout.Draw(context, point);

    internal void DrawOutline(TextOutline outline, DrawingContext context, Point point) =>
        outline.Draw(context, layout, point);

    internal void Release()
    {
        if (--_references == 0)
        {
            release();
            layout.Dispose();
        }
    }
}
