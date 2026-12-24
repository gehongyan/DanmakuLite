using System.Globalization;
using System.Windows.Documents;

namespace DanmakuLite.Controls;

public sealed class EmoticonImage : CdnThumbnail
{
    private static readonly Typeface Font = new("Microsoft YaHei UI");

    public static readonly DependencyProperty LabelProperty = DependencyProperty.Register(
        nameof(Label), typeof(string), typeof(EmoticonImage),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public EmoticonImage() : base(Stretch.Uniform, upgradeHttp: true) { }

    internal void EnablePreview() => ToolTip = new EmoticonPreview();

    internal bool FitImageWidth { get; init; }
    internal double FallbackFontSize { get; init; } = 11;

    public string? Label
    {
        get => (string?)GetValue(LabelProperty);
        set => SetValue(LabelProperty, value);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var height = Math.Min(36, availableSize.Height);
        double width = 36;
        if (FitImageWidth && Thumbnail?.ImageSource is { Width: > 0, Height: > 0 } source)
            width = height * source.Width / source.Height;
        return new Size(Math.Min(width, availableSize.Width), height);
    }

    protected override void OnRender(DrawingContext context)
    {
        if (ActualWidth < 1 || ActualHeight < 1) return;
        var bounds = new Rect(RenderSize);
        if (Thumbnail != null)
        {
            context.DrawRectangle(Thumbnail, null, bounds);
            return;
        }

        string name = Label?.Trim().Trim('[', ']') ?? "";
        var text = new FormattedText(name.Length == 0 ? "?" : name, CultureInfo.CurrentUICulture,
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
