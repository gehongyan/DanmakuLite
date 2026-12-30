using System.Globalization;
using System.Windows.Automation;
using DanmakuLite.Presentation;

namespace DanmakuLite.Controls;

// 官方图片已经包含数字。下载前和加载失败时使用同一尺寸的数字占位。
internal sealed class WealthBadge : CdnThumbnail
{
    private static readonly Typeface Digits = new(new FontFamily(MessageMetrics.NumericFont),
        FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
    private static readonly SolidColorBrush Fallback = new(
        (Color)ColorConverter.ConvertFromString(MessageMetrics.WealthFallback));

    private int _level;
    private FormattedText? _number;

    static WealthBadge() => Fallback.Freeze();

    internal WealthBadge(int level) : base(Stretch.Fill)
    {
        Width = MessageMetrics.WealthWidth;
        Height = MessageMetrics.WealthHeight;
        Margin = new Thickness(0, 0, MessageMetrics.WealthGap, 0);
        VerticalAlignment = VerticalAlignment.Center;
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);
        SetWealthLevel(level);
    }

    internal void SetWealthLevel(int level)
    {
        if (_level == level)
        {
            return;
        }

        _level = level;
        _number = null;
        Url = WealthMedalCatalog.Url(level);
        string description = $"消费等级 {level} 级";
        ToolTip = description;
        AutomationProperties.SetName(this, description);
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext context)
    {
        Rect bounds = new(RenderSize);
        double radius = bounds.Height / 2;
        if (ThumbnailSource is { } image)
        {
            // 等级底色是半透明的，沿用灯牌衬底保证浅色窗口下白字清晰。
            context.DrawRoundedRectangle(MedalBadge.DarkSurface, null, bounds, radius, radius);
            context.DrawImage(image, bounds);
            return;
        }

        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        if (_number == null || _number.PixelsPerDip != dpi)
        {
            _number = new FormattedText(_level.ToString(CultureInfo.InvariantCulture),
                CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Digits, 11, Brushes.White, dpi);
        }
        context.DrawRoundedRectangle(Fallback, null, bounds, radius, radius);
        context.DrawText(_number, new Point((bounds.Width - _number.Width) / 2, radius - _number.Height / 2));
    }
}
