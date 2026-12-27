using System.Globalization;
using System.Windows.Documents;

namespace DanmakuLite.Controls;

/// <summary>按原图比例显示表情或礼物图标。</summary>
public sealed class EmoticonImage : CdnThumbnail
{
    private static readonly Typeface Font = new("Microsoft YaHei UI");
    private double? _measuredAspect;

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
