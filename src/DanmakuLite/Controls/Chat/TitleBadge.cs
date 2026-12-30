using System.Globalization;
using System.Windows.Automation;
using DanmakuLite.Presentation;

namespace DanmakuLite.Controls;

// 独立的行内对象，图片就绪前后宽度相同。下载失败时显示官方头衔名称。
internal sealed class TitleBadge : CdnThumbnail
{
    private static readonly Typeface Face = new(new FontFamily("Microsoft YaHei UI, Segoe UI"),
        FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
    private FormattedText? _fallback;
    internal ChatTitle Title { get; }

    internal TitleBadge(ChatTitle title) : base(Stretch.Fill, highResolution: true)
    {
        Title = title;
        Width = title.Width;
        Height = ChatTitle.Height;
        Margin = new Thickness(0, 0, ChatTitle.Gap, 0);
        VerticalAlignment = VerticalAlignment.Center;
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);
        ToolTip = title.Name;
        AutomationProperties.SetName(this, title.Name);
        Url = title.ImageUrl;
    }

    protected override void OnRender(DrawingContext context)
    {
        Rect bounds = new(RenderSize);
        if (ThumbnailSource is { } image)
        {
            context.DrawImage(image, bounds);
            return;
        }

        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        if (_fallback == null || _fallback.PixelsPerDip != dpi)
        {
            _fallback = new FormattedText(Title.Name, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                Face, 11, Brushes.White, dpi)
            {
                MaxTextWidth = Math.Max(1, Title.Width - 4),
                MaxLineCount = 1,
                TextAlignment = TextAlignment.Center,
                Trimming = TextTrimming.CharacterEllipsis
            };
        }
        context.DrawRoundedRectangle(MedalBadge.DarkSurface, null, bounds, 10, 10);
        context.DrawText(_fallback, new Point(2, (bounds.Height - _fallback.Height) / 2));
    }
}
