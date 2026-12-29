namespace DanmakuLite.Desktop.Controls;

internal class OverlayText : TextBlock
{
    static OverlayText()
    {
        AffectsRender<OverlayText>(ForegroundContrast.OutlineProperty);
    }

    protected override Type StyleKeyOverride => typeof(TextBlock);

    protected override void RenderTextLayout(DrawingContext context, Point origin)
    {
        GetValue(ForegroundContrast.OutlineProperty)?.Draw(context, TextLayout, origin);
        base.RenderTextLayout(context, origin);
    }
}
