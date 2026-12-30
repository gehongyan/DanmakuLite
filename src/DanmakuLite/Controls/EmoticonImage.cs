using System.Globalization;
using System.Windows.Documents;
using System.Windows.Media.Imaging;
using DanmakuLite.Effects;
using DanmakuLite.Services.Images;

namespace DanmakuLite.Controls;

/// <summary>按原图比例显示表情或礼物图标。</summary>
public sealed class EmoticonImage : CdnThumbnail
{
    private static readonly Typeface Font = new("Microsoft YaHei UI");
    private double? _measuredAspect;
    private GiftPlayback? _playback;

    static EmoticonImage() => Motion.ModeProperty.OverrideMetadata(typeof(EmoticonImage),
        new FrameworkPropertyMetadata(OnAnimationChanged));

    internal GiftAnimationCache<BitmapSource> Animations { get; init; } = GiftPlayback.Shared;

    /// <summary>标识 <see cref="AnimationUrl"/> 依赖属性。</summary>
    public static readonly DependencyProperty AnimationUrlProperty = DependencyProperty.Register(
        nameof(AnimationUrl), typeof(string), typeof(EmoticonImage),
        new PropertyMetadata(null, OnAnimationChanged));

    /// <summary>礼物的备选动画地址。关闭动效或解码失败时使用静态缩略图。</summary>
    public string? AnimationUrl
    {
        get => (string?)GetValue(AnimationUrlProperty);
        set => SetValue(AnimationUrlProperty, value);
    }

    /// <summary>标识 <see cref="Label"/> 依赖属性。</summary>
    public static readonly DependencyProperty LabelProperty = DependencyProperty.Register(
        nameof(Label), typeof(string), typeof(EmoticonImage),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>创建等比缩放的行内图片控件。</summary>
    public EmoticonImage() : base(Stretch.Uniform, upgradeHttp: true) { }

    internal void EnablePreview() => ToolTip = new EmoticonPreview();

    internal bool FitImageWidth { get; init; }
    internal double FallbackFontSize { get; init; } = 11;

    /// <summary>图片不可用时显示的替代文字。</summary>
    public string? Label
    {
        get => (string?)GetValue(LabelProperty);
        set => SetValue(LabelProperty, value);
    }

    private double? Aspect => FitImageWidth && ThumbnailSource is { Width: > 0, Height: > 0 } source
        ? source.Width / source.Height : null;

    private static void OnAnimationChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
    {
        EmoticonImage image = (EmoticonImage)sender;
        if (image.IsLoaded && (e.Property == AnimationUrlProperty || image.AnimationUrl != null))
        {
            image.ReloadThumbnail();
        }
    }

    private protected override async Task<BitmapSource?> GetImageAsync(Uri uri, CancellationToken token)
    {
        Uri? animated = AnimationUrl == null ? null : ParseUrl(AnimationUrl, true);
        if (animated != null && Motion.IsEnabledFor(this))
        {
            _playback?.Dispose();
            _playback = new GiftPlayback(this, ReloadThumbnail);
            if (!_playback.Visible)
            {
                return null;
            }
            BitmapSource? first = await _playback.LoadAsync(animated, token);
            if (first != null || token.IsCancellationRequested)
            {
                return first;
            }
        }
        // 有些礼物只有 WebP。系统没有额外的图像扩展时，WIC 也无法读取它的首帧。
        if (uri == animated)
        {
            return await Images.GetAsync(uri, ThumbnailSize, static (source, ct) =>
                CdnImages.FetchAsync(source, () => Images.Find(source, ThumbnailSize),
                    stream => GiftDecoder.Poster(stream, ct), ct), token);
        }
        return await base.GetImageAsync(uri, token);
    }

    private protected override void OnThumbnailReset()
    {
        _playback?.Dispose();
        _playback = null;
    }

    private protected override void OnThumbnailReady()
    {
        if (!Nullable.Equals(_measuredAspect, Aspect))
        {
            InvalidateMeasure();
        }
    }

    /// <inheritdoc/>
    protected override Size MeasureOverride(Size availableSize)
    {
        // 虚拟列表在窗口缩放时会反复回收行。首次测量就用缓存比例，避免 Loaded
        // 再把占位宽度改成图片宽度，触发下一轮换行、回收和加载。
        double height = Math.Min(36, availableSize.Height);
        _measuredAspect = Aspect;
        double width = _measuredAspect is { } aspect ? height * aspect : 36;
        return new Size(Math.Min(width, availableSize.Width), height);
    }

    /// <inheritdoc/>
    protected override void OnRender(DrawingContext context)
    {
        if (ActualWidth < 1 || ActualHeight < 1)
        {
            return;
        }

        Rect bounds = new(RenderSize);
        if (_playback?.Current is { } frame)
        {
            context.DrawImage(frame, bounds);
            return;
        }
        if (Thumbnail != null)
        {
            context.DrawRectangle(Thumbnail, null, bounds);
            return;
        }

        string name = Label?.Trim().Trim('[', ']') ?? "";
        FormattedText text = new(name.Length == 0 ? "?" : name, CultureInfo.CurrentUICulture,
            FlowDirection.LeftToRight, Font, FallbackFontSize,
            TextElement.GetForeground(this), VisualTreeHelper.GetDpi(this).PixelsPerDip)
        {
            MaxTextWidth = ActualWidth,
            MaxLineCount = 2,
            TextAlignment = TextAlignment.Center,
            Trimming = TextTrimming.CharacterEllipsis
        };
        context.PushClip(new RectangleGeometry(bounds));
        context.DrawText(text, new Point(0, (ActualHeight - text.Height) / 2));
        context.Pop();
    }
}
