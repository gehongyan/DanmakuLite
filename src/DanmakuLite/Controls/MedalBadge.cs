using System.Globalization;
using System.Windows.Documents;

namespace DanmakuLite.Controls;

internal sealed class MedalBadge : Grid
{
    private readonly TextBlock _name = new()
    {
        VerticalAlignment = VerticalAlignment.Center,
        MaxWidth = 66,
        TextWrapping = TextWrapping.NoWrap,
        TextTrimming = TextTrimming.CharacterEllipsis
    };
    private readonly TextBlock? _level;
    private readonly string _guard;
    private FanMedal _medal;

    internal MedalBadge(FanMedal medal, bool showLevel = true, bool showGuardIcon = true)
    {
        _medal = medal;
        _guard = showGuardIcon ? medal.GuardLevel switch { 1 => "总督", 2 => "提督", 3 => "舰长", _ => "" } : "";
        Margin = new Thickness(_guard.Length > 0 ? 4 : 0, 0, 5, 0);
        Height = 18;
        TextElement.SetFontSize(this, 11);
        TextElement.SetFontWeight(this, FontWeights.Bold);
        Border surface = new()
        { CornerRadius = new CornerRadius(9) };
        Border fill = new()
        { CornerRadius = surface.CornerRadius };
        StackPanel row = new()
        { Orientation = Orientation.Horizontal, Margin = new Thickness(7, 0, showLevel ? 2 : 7, 0) };
        Children.Add(surface);
        Children.Add(fill);
        Children.Add(row);
        if (_guard.Length > 0)
        {
            if (medal.GuardIcon != null)
            {
                row.Children.Add(new EmoticonImage
                {
                    Width = 21,
                    Height = 21,
                    Margin = new Thickness(-11, -2, 2, -1),
                    Url = medal.GuardIcon,
                    Label = _guard,
                    FallbackFontSize = 10
                });
            }
            else
            {
                row.Children.Add(new TextBlock
                {
                    Text = _guard,
                    Margin = new Thickness(0, 0, 3, 0),
                    VerticalAlignment = VerticalAlignment.Center
                });
            }
        }
        row.Children.Add(_name);
        Color levelColor;
        // 半透明渐变叠在固定深色底上，外层仍跟随窗口前景透明度。
        if (ParseColor(medal.ColorStart) is { } start)
        {
            surface.Background = new SolidColorBrush(Color.FromRgb(14, 25, 47));
            fill.Background = new LinearGradientBrush(start, ParseColor(medal.ColorEnd) ?? start,
                new Point(0, 1), new Point(1, 0));
            fill.BorderBrush = new SolidColorBrush(ParseColor(medal.ColorBorder) ?? start);
            fill.BorderThickness = new Thickness(1);
            TextElement.SetForeground(row, new SolidColorBrush(ParseColor(medal.ColorText) ?? Colors.White));
            levelColor = ParseColor(medal.ColorLevel) ?? Color.FromArgb(56, 16, 24, 51);
        }
        else
        {
            surface.SetResourceReference(Border.BackgroundProperty, "MedalFill");
            row.SetResourceReference(TextElement.ForegroundProperty, "MedalInk");
            levelColor = Color.FromRgb(65, 104, 153);
        }
        if (showLevel)
        {
            _level = new TextBlock
            {
                Foreground = Brushes.White,
                VerticalAlignment = VerticalAlignment.Center,
                TextAlignment = TextAlignment.Center
            };
            row.Children.Add(new Border
            {
                Background = new SolidColorBrush(levelColor),
                Height = 14,
                MinWidth = 16,
                Padding = new Thickness(4, 0, 4, 0),
                Margin = new Thickness(4, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                CornerRadius = new CornerRadius(7),
                Child = _level
            });
        }

        UpdateText();
    }

    internal bool TryUpdate(FanMedal next)
    {
        if (_medal == next)
        {
            return true;
        }

        // 大航海档位、图标或任一配色不同，调用方需要换成新的灯牌。
        if ((_medal with { Name = next.Name, Level = next.Level }) != next)
        {
            return false;
        }

        _medal = next;
        UpdateText();
        return true;
    }

    private void UpdateText()
    {
        _name.Text = _medal.Name;
        string description = _medal.Name;
        if (_level != null)
        {
            _level.Text = _medal.Level.ToString(CultureInfo.InvariantCulture);
            description += $" · {_medal.Level} 级";
        }

        if (_guard.Length > 0)
        {
            description += $" · {_guard}";
        }

        ToolTip = description;
        System.Windows.Automation.AutomationProperties.SetName(this, description);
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
