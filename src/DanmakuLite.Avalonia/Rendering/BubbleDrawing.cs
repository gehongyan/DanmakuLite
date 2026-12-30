using Avalonia.Media.Immutable;
using DanmakuLite.Desktop.Controls.Images;
using DanmakuLite.Presentation;

namespace DanmakuLite.Desktop.Rendering;

internal sealed class BubbleDrawing : IDisposable
{
    private readonly ImageCache _images;
    private readonly string? _url;
    private readonly IBrush? _tint;
    private ImageHandle? _image;

    internal double CornerInset { get; }

    internal BubbleDrawing(BubbleStyle style, ImageCache images, Action repaint)
    {
        CornerInset = style.CornerInset;
        _images = images;
        _url = style.ImageUrl;
        _tint = style.Tint is uint tint ? new ImmutableSolidColorBrush(tint) : null;
        SetRepaint(repaint);
    }

    internal void SetRepaint(Action? repaint)
    {
        _image?.Dispose();
        _image = repaint != null && _url != null ? _images.Acquire(_url, repaint, preview: true) : null;
    }

    internal void Draw(DrawingContext context, Rect bounds, bool pending)
    {
        using var opacity = pending ? context.PushOpacity(BubbleStyle.PendingOpacity) : default;
        if (_tint != null)
        {
            context.DrawRectangle(_tint, null, bounds, 4, 4);
        }
        if (_image?.Bitmap is not { } bitmap)
        {
            return;
        }
        Size size = bitmap.Size;
        for (int row = 0; row < 3; row++)
        {
            BubbleSlice y = BubbleSlice.Row(row, bounds.Height);
            for (int column = 0; column < 3; column++)
            {
                BubbleSlice x = BubbleSlice.Column(column, bounds.Width);
                if (x.Length > 0 && y.Length > 0)
                {
                    Rect source = new(x.Source * size.Width, y.Source * size.Height,
                        x.Span * size.Width, y.Span * size.Height);
                    Rect target = new(bounds.X + x.Offset, bounds.Y + y.Offset, x.Length, y.Length);
                    context.DrawImage(bitmap, source, target);
                }
            }
        }
    }

    public void Dispose() => SetRepaint(null);
}
