using System.Globalization;

namespace DanmakuLite.Controls;

public sealed class Avatar : CdnThumbnail
{
    public static readonly DependencyProperty NameTextProperty = DependencyProperty.Register(
        nameof(NameText), typeof(string), typeof(Avatar),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    private static readonly Typeface Font = new(new FontFamily("Microsoft YaHei UI"),
        FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);

    public Avatar() : base(Stretch.UniformToFill) { }

    public string? NameText
    {
        get => (string?)GetValue(NameTextProperty);
        set => SetValue(NameTextProperty, value);
    }

    protected override void OnRender(DrawingContext context)
    {
        double radius = Math.Min(ActualWidth, ActualHeight) / 2;
        if (radius <= 0) return;
        var center = new Point(ActualWidth / 2, ActualHeight / 2);
        if (Thumbnail != null)
        {
            context.DrawEllipse(Thumbnail, null, center, radius, radius);
            return;
        }

        string name = NameText?.Trim() ?? "";
        string initial = name.Length == 0 ? "?" : StringInfo.GetNextTextElement(name);
        context.DrawEllipse(Brushes.PaleTurquoise, null, center, radius, radius);
        var label = new FormattedText(initial, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
            Font, radius, Brushes.DarkSlateGray, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        context.PushClip(new EllipseGeometry(center, radius, radius));
        context.DrawText(label, new Point(center.X - label.Width / 2, center.Y - label.Height / 2));
        context.Pop();
    }
}
