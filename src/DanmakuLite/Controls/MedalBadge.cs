using System.Globalization;
using System.Windows.Automation;
using System.Windows.Documents;

namespace DanmakuLite.Controls;

// 灯牌的底色、名称和等级共用一个绘制面。只有需要下载的舰队图标使用独立控件。
internal sealed class MedalBadge : Decorator
{
    private static readonly DependencyProperty FillProperty = DependencyProperty.Register(
        "Fill", typeof(Brush), typeof(MedalBadge),
        new FrameworkPropertyMetadata(Brushes.Transparent, FrameworkPropertyMetadataOptions.AffectsRender));

    private static readonly Brush DarkSurface = FrozenBrush(Color.FromRgb(14, 25, 47));
    private static readonly Brush DefaultLevel = FrozenBrush(Color.FromRgb(65, 104, 153));
    private readonly bool _showLevel;
    private readonly string _guard;
    private readonly Brush? _gradient;
    private readonly Pen? _outline;
    private readonly Brush _levelBrush;
    private FanMedal _medal;
    private FormattedText? _name;
    private FormattedText? _level;
    private FormattedText? _guardLabel;
    private double _nameLeft;
    private double _levelWidth;

    internal MedalBadge(FanMedal medal, bool showLevel = true, bool showGuardIcon = true)
    {
        _medal = medal;
        _showLevel = showLevel;
        _guard = showGuardIcon ? medal.GuardLevel switch { 1 => "总督", 2 => "提督", 3 => "舰长", _ => "" } : "";
        Margin = new Thickness(_guard.Length > 0 ? 4 : 0, 0, 5, 0);
        Height = 18;
        if (_guard.Length > 0 && medal.GuardIcon != null)
        {
            Child = new EmoticonImage
            {
                Width = 21,
                Height = 21,
                Url = medal.GuardIcon,
                Label = _guard,
                FallbackFontSize = 10
            };
        }

        if (ParseColor(medal.ColorStart) is { } start)
        {
            LinearGradientBrush gradient = new(start, ParseColor(medal.ColorEnd) ?? start,
                new Point(0, 1), new Point(1, 0));
            gradient.Freeze();
            _gradient = gradient;
            _outline = new Pen(FrozenBrush(ParseColor(medal.ColorBorder) ?? start), 1);
            _outline.Freeze();
            SetValue(FillProperty, DarkSurface);
            TextElement.SetForeground(this, FrozenBrush(ParseColor(medal.ColorText) ?? Colors.White));
            _levelBrush = FrozenBrush(ParseColor(medal.ColorLevel) ?? Color.FromArgb(56, 16, 24, 51));
        }
        else
        {
            SetResourceReference(FillProperty, "MedalFill");
            SetResourceReference(TextElement.ForegroundProperty, "MedalInk");
            _levelBrush = DefaultLevel;
        }
        UpdateText();
    }

    internal string NameText => _medal.Name;
    internal string? LevelText => _showLevel ? _medal.Level.ToString(CultureInfo.InvariantCulture) : null;
    internal string GuardText => _guard;

    internal bool TryUpdate(FanMedal next)
    {
        if (_medal == next)
        {
            return true;
        }
        if ((_medal with { Name = next.Name, Level = next.Level }) != next)
        {
            return false;
        }
        _medal = next;
        UpdateText();
        InvalidateMeasure();
        InvalidateVisual();
        return true;
    }

    private void UpdateText()
    {
        string description = NameText;
        if (_showLevel)
        {
            description += $" · {_medal.Level} 级";
        }
        if (_guard.Length > 0)
        {
            description += $" · {_guard}";
        }

        ToolTip = description;
        AutomationProperties.SetName(this, description);
    }

    private static SolidColorBrush FrozenBrush(Color color)
    {
        SolidColorBrush brush = new(color);
        brush.Freeze();
        return brush;
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        InvalidateMeasure();
        InvalidateVisual();
    }

    protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.Property == TextElement.ForegroundProperty || e.Property == TextElement.FontFamilyProperty
            || e.Property == TextOptions.TextFormattingModeProperty)
        {
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    protected override Size MeasureOverride(Size constraint)
    {
        Child?.Measure(new Size(21, 21));
        double scale = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        Typeface face = new(TextElement.GetFontFamily(this), FontStyles.Normal,
            FontWeights.Bold, FontStretches.Normal);
        Brush ink = TextElement.GetForeground(this);
        TextFormattingMode mode = TextOptions.GetTextFormattingMode(this);
        FormattedText Label(string text, Brush brush) => new(text, CultureInfo.CurrentUICulture,
            FlowDirection.LeftToRight, face, 11, brush, null, mode, scale)
        {
            MaxLineCount = 1,
            Trimming = TextTrimming.CharacterEllipsis
        };

        _name = Label(NameText, ink);
        _name.MaxTextWidth = 66;
        _guardLabel = Child == null && _guard.Length > 0 ? Label(_guard, ink) : null;
        _level = LevelText is { } value ? Label(value, Brushes.White) : null;
        _nameLeft = Child != null ? 19 : _guardLabel != null ? 10 + _guardLabel.Width : 7;
        _levelWidth = _level != null ? Math.Max(16, 8 + _level.Width) : 0;
        double width = _nameLeft + _name.Width + (_level == null ? 7 : 6 + _levelWidth);
        return new Size(Math.Ceiling(width * scale) / scale, 18);
    }

    protected override Size ArrangeOverride(Size arrangeSize)
    {
        Child?.Arrange(new Rect(-4, -2, 21, 21));
        return arrangeSize;
    }

    protected override void OnRender(DrawingContext context)
    {
        base.OnRender(context);
        if (_name == null || RenderSize.Width <= 1 || RenderSize.Height <= 1)
        {
            return;
        }
        Rect bounds = new(RenderSize);
        context.DrawRoundedRectangle((Brush)GetValue(FillProperty), null, bounds, 9, 9);
        if (_gradient != null)
        {
            bounds.Inflate(-.5, -.5);
            context.DrawRoundedRectangle(_gradient, _outline, bounds, 8.5, 8.5);
        }
        if (_guardLabel != null)
        {
            context.DrawText(_guardLabel, new Point(7, (18 - _guardLabel.Height) / 2));
        }
        context.DrawText(_name, new Point(_nameLeft, (18 - _name.Height) / 2));
        if (_level != null)
        {
            double left = RenderSize.Width - 2 - _levelWidth;
            context.DrawRoundedRectangle(_levelBrush, null, new Rect(left, 2, _levelWidth, 14), 7, 7);
            context.DrawText(_level, new Point(left + (_levelWidth - _level.Width) / 2, (18 - _level.Height) / 2));
        }
    }

    internal static Color? ParseColor(string? value)
    {
        if (value is not { Length: 7 or 9 } || value[0] != '#'
            || !uint.TryParse(
                value.AsSpan(1),
                NumberStyles.AllowHexSpecifier,
                CultureInfo.InvariantCulture,
                out uint rgba))
        {
            return null;
        }

        if (value.Length == 7)
        {
            rgba = (rgba << 8) | 255;
        }

        return Color.FromArgb((byte)rgba, (byte)(rgba >> 24), (byte)(rgba >> 16), (byte)(rgba >> 8));
    }
}
