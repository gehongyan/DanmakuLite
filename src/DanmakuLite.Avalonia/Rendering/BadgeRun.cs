using Avalonia.Media.Immutable;
using Avalonia.Media.TextFormatting;
using DanmakuLite.Desktop.Controls.Images;
using DanmakuLite.Presentation;
using DanmakuLite.Themes;

namespace DanmakuLite.Desktop.Rendering;

internal sealed class BadgeRun : DrawableTextRun, IOutlinedRun, IDisposable
{
    private readonly BadgeLabel _label;
    private bool _released;
    private readonly IBrush _fill;
    private readonly Pen? _outline;
    private readonly double _radius;
    private readonly double _height;
    private readonly double _width;
    private readonly ImageHandle? _guard;
    private readonly BadgeLabel? _role;
    private readonly BadgeLabel? _level;
    private readonly IBrush? _levelBrush;
    private readonly double _labelLeft;
    private readonly double _trailing;
    private readonly double _levelWidth;
    private readonly bool _medal;
    internal static readonly IBrush MedalBase = new ImmutableSolidColorBrush(0xFF0E192F);
    private static readonly IBrush LevelDefault = new ImmutableSolidColorBrush(0xFF416899);
    private static readonly IBrush LevelShade = new ImmutableSolidColorBrush(0x38101833);

    internal BadgeRun(FeedTypography font, string label, double size, ISolidColorBrush text, IBrush fill,
        IBrush? border = null, double trailing = 5)
    {
        Properties = FeedTypography.Style(FeedTypography.Strong, size, text);
        _label = font.Label(label, size, text);
        _fill = fill;
        _outline = border == null ? null : new Pen(border, 1);
        _radius = label == "SC" ? 4 : 5;
        _height = Math.Ceiling(_label.Height + 2);
        _width = Math.Ceiling(_label.Width) + 10;
        _labelLeft = 5;
        _trailing = trailing;
    }

    private BadgeRun(FeedTypography font)
    {
        Properties = font.Body;
        _label = font.Label("房", 11, font.Colors.Gold);
        _fill = Brushes.Transparent;
        _outline = new Pen(font.Colors.Gold, 1);
        _width = _height = 17;
        _radius = _height / 2;
        _labelLeft = (_width - _label.Width) / 2;
        _trailing = 5;
    }

    internal static BadgeRun RoomAdmin(FeedTypography font) => new(font);

    internal BadgeRun(FanMedal medal, FeedTypography font, ImageCache images, Action repaint,
        bool fullMedal = false)
    {
        Properties = font.Body;
        Palette palette = font.Colors;
        const double size = 11;
        Color? start = Read(medal.ColorStart);
        ISolidColorBrush text = ColorBrush(medal.ColorText) ?? (start != null ? Brushes.White : palette.MedalInk);
        _label = font.Label(medal.Name, size, text, 66);
        _medal = true;
        _height = 18;
        _radius = 9;
        _trailing = 5;
        _fill = start is { } first ? Gradient(first, Read(medal.ColorEnd) ?? first) : palette.Medal;
        if (start is { } color)
        {
            _outline = new Pen(ColorBrush(medal.ColorBorder) ?? new ImmutableSolidColorBrush(color), 1);
        }

        _labelLeft = 7;
        if ((fullMedal || font.Display.ShowGuardIcon) && medal.GuardLevel is >= 1 and <= 3)
        {
            _guard = images.Acquire(medal.GuardIcon, repaint);
            string role = medal.GuardLevel switch { 1 => "总督", 2 => "提督", _ => "舰长" };
            _role = font.Label(role, _guard == null ? size : 10, text);
            _labelLeft = _guard == null ? 10 + _role.Width : MessageMetrics.GuardNameLeft;
        }
        if (fullMedal || font.Display.ShowMedalLevel)
        {
            _level = font.Label($"{medal.Level}", size, Brushes.White);
            _levelWidth = Math.Max(16, _level.Width + 8);
            _levelBrush = start == null ? LevelDefault : ColorBrush(medal.ColorLevel) ?? LevelShade;
        }
        _width = Math.Ceiling(_labelLeft + _label.Width + (_level == null ? 7 : 6 + _levelWidth));
    }

    public override TextRunProperties Properties { get; }
    public override int Length => 1;
    internal double ContentWidth => _width;
    public override Size Size => new(_width + _trailing, _height);
    public override double Baseline => _height / 2 + _label.Baseline - _label.Height / 2;

    private static Color? Read(string? color) => MedalColor.Parse(color) is uint argb ? Color.FromUInt32(argb) : null;

    private static ISolidColorBrush? ColorBrush(string? color) =>
        Read(color) is { } value ? new ImmutableSolidColorBrush(value) : null;

    private static IBrush Gradient(Color start, Color end)
    {
        if (start == end)
        {
            return new ImmutableSolidColorBrush(start);
        }
        return new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
            EndPoint = new RelativePoint(1, 0, RelativeUnit.Relative),
            GradientStops = { new GradientStop(start, 0), new GradientStop(end, 1) }
        };
    }

    public void DrawOutline(TextOutline outline, DrawingContext context, Point origin)
    {
        if (!_medal && _fill is ISolidColorBrush { Color.A: < 255 })
        {
            _label.DrawOutline(outline, context, LabelPosition(origin));
        }
    }

    private Point LabelPosition(Point origin) =>
        new(origin.X + _labelLeft, origin.Y + (_height - _label.Height) / 2);

    public override void Draw(DrawingContext context, Point origin)
    {
        double x = origin.X;
        double y = origin.Y;
        Rect bounds = new(x, y, _width, _height);
        if (_outline != null)
        {
            if (_medal)
            {
                context.DrawRectangle(MedalBase, null, bounds, 9, 9);
            }
            bounds = bounds.Deflate(0.5);
        }
        context.DrawRectangle(_fill, _outline, bounds, _radius, _radius);
        double center = y + _height / 2;
        if (_guard?.Bitmap is { } icon)
        {
            context.DrawImage(icon, new Rect(x, y - 2, MessageMetrics.GuardIconSize, MessageMetrics.GuardIconSize));
        }
        else if (_role != null)
        {
            _role.Draw(context, new Point(x + (_guard == null ? 7 : 1), center - _role.Height / 2));
        }

        _label.Draw(context, LabelPosition(origin));
        if (_level != null)
        {
            double offset = x + _width - _levelWidth - 2;
            context.DrawRectangle(_levelBrush, null, new Rect(offset, y + 2, _levelWidth, 14), 7, 7);
            _level.Draw(context, new Point(offset + (_levelWidth - _level.Width) / 2, center - _level.Height / 2));
        }
    }

    public void Dispose()
    {
        if (_released)
        {
            return;
        }
        _released = true;
        _label.Release();
        _guard?.Dispose();
        _role?.Release();
        _level?.Release();
    }
}
