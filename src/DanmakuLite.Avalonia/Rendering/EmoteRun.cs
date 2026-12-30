using Avalonia.Media.TextFormatting;
using DanmakuLite.Desktop.Controls.Images;

namespace DanmakuLite.Desktop.Rendering;

internal sealed class EmoteRun : DrawableTextRun, IOutlinedRun, IDisposable
{
    private readonly IImageHandle? _image;
    private readonly TextLayout _fallback;
    private readonly double _side;

    internal EmoteRun(ImageCache images, string url, string fallback, FeedTypography font, double side,
        Action paint, double? fallbackSize = null, string? title = null,
        Control? owner = null, string? animation = null)
    {
        Url = url;
        Title = title ?? fallback;
        Properties = font.Body;
        _side = side;
        _image = images.AcquireInline(url, paint, owner, animation);
        _fallback = new TextLayout(fallback, FeedTypography.Regular, fallbackSize ?? font.Size - 2,
            font.Colors.Muted, textTrimming: TextTrimming.CharacterEllipsis, maxWidth: side, maxLines: 1);
    }

    public override TextRunProperties Properties { get; }
    public override int Length => 1;
    public override Size Size => new(_side + 3, _side);
    public override double Baseline => _side * 0.78;
    internal string Url { get; }
    internal string Title { get; }
    internal Rect Bounds { get; private set; }

    private Point Centered(Point origin) => new(origin.X + (_side - _fallback.Width) / 2,
        origin.Y + (_side - _fallback.Height) / 2);

    public void DrawOutline(TextOutline outline, DrawingContext context, Point origin)
    {
        if (_image?.Bitmap == null)
        {
            outline.Draw(context, _fallback, Centered(origin));
        }
    }

    public override void Draw(DrawingContext context, Point origin)
    {
        // 直接记录排版器给出的最终位置，指针命中无需再次排版或为每个表情创建控件。
        Bounds = new Rect(origin, new Size(_side, _side));
        if (_image?.Bitmap is { } bitmap)
        {
            double scale = _side / Math.Max(bitmap.Size.Width, bitmap.Size.Height);
            Size size = bitmap.Size * scale;
            context.DrawImage(bitmap, Bounds.CenterRect(new Rect(size)));
        }
        else
        {
            _fallback.Draw(context, Centered(origin));
        }
    }

    public void Dispose()
    {
        _image?.Dispose();
        _fallback.Dispose();
    }
}
