using Avalonia.Media.TextFormatting;
using DanmakuLite.Desktop.Controls.Images;
using DanmakuLite.Presentation;

namespace DanmakuLite.Desktop.Rendering;

internal sealed class TitleRun : DrawableTextRun, IDisposable
{
    private readonly ImageCache _images;
    private readonly ChatTitle _title;
    private readonly BadgeLabel _label;
    private ImageHandle? _image;
    private bool _released;

    internal TitleRun(ChatTitle title, FeedTypography font, ImageCache images, Action repaint)
    {
        _images = images;
        _title = title;
        _label = font.Label(title.Name, 11, Brushes.White, title.Width - 4);
        Properties = font.Body;
        SetRepaint(repaint);
    }

    public override TextRunProperties Properties { get; }
    public override int Length => 1;
    public override Size Size => new(_title.Width + ChatTitle.Gap, ChatTitle.Height);
    public override double Baseline => ChatTitle.Height / 2d + _label.Baseline - _label.Height / 2;

    internal void SetRepaint(Action? repaint)
    {
        _image?.Dispose();
        _image = repaint == null ? null : _images.Acquire(_title.ImageUrl, repaint, preview: true);
    }

    public override void Draw(DrawingContext context, Point origin)
    {
        Rect bounds = new(origin, new Size(_title.Width, ChatTitle.Height));
        if (_image?.Bitmap is { } bitmap)
        {
            context.DrawImage(bitmap, bounds);
            return;
        }

        context.DrawRectangle(BadgeRun.MedalBase, null, bounds, 10, 10);
        _label.Draw(context, new Point(bounds.Center.X - _label.Width / 2, bounds.Center.Y - _label.Height / 2));
    }

    public void Dispose()
    {
        if (!_released)
        {
            _released = true;
            SetRepaint(null);
            _label.Release();
        }
    }
}
