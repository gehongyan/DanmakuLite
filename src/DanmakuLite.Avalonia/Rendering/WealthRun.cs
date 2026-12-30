using System.Globalization;
using Avalonia.Media.Immutable;
using Avalonia.Media.TextFormatting;
using DanmakuLite.Desktop.Controls.Images;
using DanmakuLite.Presentation;

namespace DanmakuLite.Desktop.Rendering;

// 官方图案自带数字，未命中图片时的数字占位和原图共用相同的排版尺寸。
internal sealed class WealthRun : DrawableTextRun, IDisposable
{
    private static readonly IBrush Fallback = new ImmutableSolidColorBrush(Color.Parse(MessageMetrics.WealthFallback));
    private readonly BadgeLabel _number;
    private readonly ImageCache _images;
    private readonly string? _url;
    private ImageHandle? _image;
    private bool _released;

    internal WealthRun(int level, FeedTypography font, ImageCache images, Action repaint)
    {
        Properties = font.Body;
        _number = font.Label(level.ToString(CultureInfo.InvariantCulture), 11, Brushes.White);
        _images = images;
        _url = WealthMedalCatalog.Url(level);
        SetRepaint(repaint);
    }

    public override TextRunProperties Properties { get; }
    public override int Length => 1;
    public override Size Size => new(
        MessageMetrics.WealthWidth + MessageMetrics.WealthGap, MessageMetrics.WealthHeight);
    public override double Baseline => MessageMetrics.WealthHeight / 2 + _number.Baseline - _number.Height / 2;

    // 回看缓存保留断行结果，离开可视区时释放图片订阅，取出后再绑定新的行。
    internal void SetRepaint(Action? repaint)
    {
        _image?.Dispose();
        _image = repaint != null && _url != null ? _images.Acquire(_url, repaint) : null;
    }

    public override void Draw(DrawingContext context, Point origin)
    {
        Rect bounds = new(origin, new Size(MessageMetrics.WealthWidth, MessageMetrics.WealthHeight));
        double radius = bounds.Height / 2;
        if (_image?.Bitmap is { } bitmap)
        {
            context.DrawRectangle(BadgeRun.MedalBase, null, bounds, radius, radius);
            context.DrawImage(bitmap, bounds);
            return;
        }

        context.DrawRectangle(Fallback, null, bounds, radius, radius);
        _number.Draw(context, new Point(bounds.Center.X - _number.Width / 2, bounds.Center.Y - _number.Height / 2));
    }

    public void Dispose()
    {
        if (!_released)
        {
            _released = true;
            SetRepaint(null);
            _number.Release();
        }
    }
}
