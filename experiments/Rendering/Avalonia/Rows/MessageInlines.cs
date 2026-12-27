using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Layout;
using Avalonia.Media;
using DanmakuLite.Bilibili.Messages;

namespace RenderLab.AvaloniaApp;

internal sealed class MessageInlines : TextBlock
{
    private readonly TextBlock _wealth = BadgeLabel(ControlPalette.Gold, FontWeight.SemiBold);
    private readonly TextBlock _medalName = BadgeLabel(ControlPalette.MedalInk, FontWeight.Bold);
    private readonly TextBlock _medalLevel = BadgeLabel(ControlPalette.Ink, FontWeight.Bold);
    private readonly Run _nickname = new() { FontWeight = FontWeight.SemiBold };
    private readonly Run? _body;
    private readonly InlineUIContainer _wealthBadge;
    private readonly InlineUIContainer _medalBadge;
    private readonly InlineCollection _parts = new();

    internal MessageInlines(MessageKind kind)
    {
        // 本实验固定使用 14 号微软雅黑。以同一行高和基线对齐内嵌控件与自绘对照组。
        TextWrapping = TextWrapping.Wrap;
        LineHeight = 18;
        Inlines = _parts;
        _wealthBadge = InlineBadge(Wealth());
        _medalBadge = InlineBadge(Medal());
        _nickname.Foreground = kind switch
        {
            MessageKind.Gift => ControlPalette.Mint,
            MessageKind.SuperChat => ControlPalette.Gold,
            _ => ControlPalette.Muted
        };
        _parts.Add(_nickname);
        if (kind != MessageKind.SuperChat)
        {
            bool gift = kind == MessageKind.Gift;
            _parts.Add(new Run(gift ? "\u00a0送出\u00a0" : "\u00a0\u00a0") { Foreground = ControlPalette.Ink });
            _body = new Run
            {
                FontWeight = gift ? FontWeight.SemiBold : FontWeight.Normal,
                Foreground = gift ? ControlPalette.Mint : ControlPalette.Ink
            };
            _parts.Add(_body);
        }
    }

    internal void Update(LiveMessage message)
    {
        bool wealth = message.WealthLevel > 0;
        if (wealth)
        {
            _wealth.Text = $"Lv.{message.WealthLevel}";
        }
        if (message.Medal is { } medal)
        {
            _medalName.Text = medal.Name;
            _medalLevel.Text = medal.Level.ToString(CultureInfo.InvariantCulture);
        }

        SetBadge(_wealthBadge, wealth, 0);
        SetBadge(_medalBadge, message.Medal != null, wealth ? 1 : 0);
        _nickname.Text = message.Nickname;
        if (_body != null)
        {
            _body.Text = message.Text;
        }
    }

    private void SetBadge(InlineUIContainer badge, bool visible, int position)
    {
        if (visible == _parts.Contains(badge))
        {
            return;
        }

        if (visible)
        {
            _parts.Insert(position, badge);
        }
        else
        {
            _parts.Remove(badge);
        }
    }

    private static TextBlock BadgeLabel(IBrush ink, FontWeight weight) => new()
    {
        FontSize = 11,
        FontWeight = weight,
        Foreground = ink,
        VerticalAlignment = VerticalAlignment.Center
    };

    private static InlineUIContainer InlineBadge(Control badge)
    {
        SetBaselineOffset(badge, 14);
        return new InlineUIContainer(badge) { BaselineAlignment = BaselineAlignment.Center };
    }

    private Border Wealth() => new()
    {
        Background = ControlPalette.GoldPanel,
        BorderBrush = ControlPalette.GoldLine,
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(5),
        Height = 18,
        Margin = new Thickness(0, 0, 5, 0),
        Padding = new Thickness(4, 0),
        Child = _wealth
    };

    private Border Medal() => new()
    {
        Background = ControlPalette.MedalFill,
        CornerRadius = new CornerRadius(9),
        Height = 18,
        Margin = new Thickness(0, 0, 5, 0),
        Padding = new Thickness(7, 0, 2, 0),
        Child = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 4,
            Children =
            {
                _medalName,
                new Border
                {
                    Height = 14,
                    MinWidth = 16,
                    VerticalAlignment = VerticalAlignment.Center,
                    Background = ControlPalette.LevelFill,
                    Padding = new Thickness(4, 0),
                    CornerRadius = new CornerRadius(7),
                    Child = _medalLevel
                }
            }
        }
    };
}
