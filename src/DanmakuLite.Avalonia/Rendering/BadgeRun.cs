using Avalonia.Media.Immutable;
using Avalonia.Media.TextFormatting;
using DanmakuLite.Desktop.Controls.Images;
using DanmakuLite.Themes;

namespace DanmakuLite.Desktop.Rendering;

internal sealed class BadgeRun : DrawableTextRun, IDisposable
{
    private readonly TextLayout _label;
    private readonly IBrush _fill;
    private readonly Pen? _outline;
    private readonly double _radius;
    private readonly double _height;
    private readonly double _width;
    private readonly ImageHandle? _guard;
    private readonly TextLayout? _role;
    private readonly TextLayout? _level;
    private readonly IBrush? _levelBrush;
    private readonly double _iconWidth;

    internal BadgeRun(string label, double size, IBrush text, IBrush fill, IBrush? border = null)
    {
        Properties = FeedTypography.Style(FeedTypography.Strong, size, text);
        _label = Label(label, size, text);
        _fill = fill;
        _outline = border == null ? null : new Pen(border, 1);
        _radius = 4;
        _height = Math.Ceiling(Math.Max(_label.Height + 1, size + 6));
        _width = Math.Ceiling(_label.Width) + 9;
    }

    internal BadgeRun(FanMedal medal, FeedTypography font, ImageCache images, Action repaint)
    {
        Properties = font.Body;
        Palette palette = font.Colors;
        double size = Math.Max(10, font.Size - 2.5);
        Color? start = Read(medal.ColorStart);
        IBrush text = ColorBrush(medal.ColorText) ?? (start != null ? Brushes.White : palette.MedalInk);
        _label = Label(medal.Name, size, text, 92);
        _height = Math.Ceiling(Math.Max(_label.Height + 1, size + 6));
        _radius = _height / 2;
        _fill = start is { } first ? Gradient(first, Read(medal.ColorEnd) ?? first) : palette.Medal;
        if (ColorBrush(medal.ColorBorder) is { } border)
        {
            _outline = new Pen(border, 1);
        }

        if (font.Display.ShowGuardIcon && medal.GuardLevel is >= 1 and <= 3)
        {
            _guard = images.Acquire(medal.GuardIcon, repaint);
            string role = medal.GuardLevel switch { 1 => "总", 2 => "提", _ => "舰" };
            _role = Label(role, size - 1, text);
            _iconWidth = _height + 1;
        }
        if (font.Display.ShowMedalLevel)
        {
            _level = Label($"{medal.Level}", size, text);
            _levelBrush = ColorBrush(medal.ColorLevel) ?? new ImmutableSolidColorBrush(0x3DFFFFFF);
        }
        _width = Math.Ceiling(_label.Width) + (_iconWidth > 0 ? _iconWidth + 2 : 7)
            + (_level == null ? 7 : Math.Ceiling(_level.Width) + 13);
    }

    public override TextRunProperties Properties { get; }
    public override int Length => 1;
    public override Size Size => new(_width + 5, _height + 2);
    public override double Baseline => 1 + _height / 2 + _label.Baseline - _label.Height / 2;

    private static TextLayout Label(string value, double size, IBrush text, double limit = 110) =>
        new(value, FeedTypography.Strong, size, text, maxLines: 1, maxWidth: limit,
            textTrimming: TextTrimming.CharacterEllipsis);

    private static Color? Read(string? color) => MedalColor.Parse(color) is uint argb ? Color.FromUInt32(argb) : null;

    private static IBrush? ColorBrush(string? color) =>
        Read(color) is { } value ? new ImmutableSolidColorBrush(value) : null;

    private static IBrush Gradient(Color start, Color end)
    {
        if (start == end)
        {
            return new ImmutableSolidColorBrush(start);
        }
        return new LinearGradientBrush
        {
            StartPoint = RelativePoint.TopLeft,
            EndPoint = new RelativePoint(1, 0, RelativeUnit.Relative),
            GradientStops = { new GradientStop(start, 0), new GradientStop(end, 1) }
        };
    }

    public override void Draw(DrawingContext context, Point origin)
    {
        double x = origin.X;
        double y = origin.Y + 1;
        context.DrawRectangle(_fill, _outline, new Rect(x + .5, y + .5, _width - 1, _height - 1), _radius, _radius);
        double center = y + _height / 2;
        if (_guard?.Bitmap is { } icon)
        {
            context.DrawImage(icon, new Rect(x + 1, y, _height, _height));
        }
        else if (_role != null)
        {
            _role.Draw(context, new Point(x + (_iconWidth - _role.Width) / 2, center - _role.Height / 2));
        }

        double left = _iconWidth > 0 ? _iconWidth + 2 : _radius == 4 ? 4.5 : 7;
        _label.Draw(context, new Point(x + left, center - _label.Height / 2));
        if (_level != null)
        {
            double width = Math.Ceiling(_level.Width) + 8;
            double offset = x + _width - width - 2;
            context.DrawRectangle(_levelBrush, null, new Rect(offset, y + 2, width, _height - 4), _radius, _radius);
            _level.Draw(context, new Point(offset + (width - _level.Width) / 2, center - _level.Height / 2));
        }
    }

    public void Dispose()
    {
        _label.Dispose();
        _guard?.Dispose();
        _role?.Dispose();
        _level?.Dispose();
    }
}
