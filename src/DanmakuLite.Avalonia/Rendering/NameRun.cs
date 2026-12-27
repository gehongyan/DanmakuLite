using Avalonia.Media.TextFormatting;

namespace DanmakuLite.Desktop.Rendering;

// 中文短昵称紧跟多个徽章时按整体换行。较长的昵称仍允许断行。
internal sealed class NameRun : DrawableTextRun, IDisposable
{
    private readonly TextLayout _name;
    private readonly int _gap;

    internal NameRun(string text, TextRunProperties style, int gap)
    {
        Properties = style;
        _gap = gap;
        _name = new TextLayout(text, style.Typeface, style.FontRenderingEmSize, style.ForegroundBrush);
    }

    public override TextRunProperties Properties { get; }
    public override int Length => 1;
    public override Size Size => new(_name.Width + _gap, _name.Height);
    public override double Baseline => _name.Baseline;
    public override void Draw(DrawingContext context, Point origin) => _name.Draw(context, origin);
    public void Dispose() => _name.Dispose();
}
