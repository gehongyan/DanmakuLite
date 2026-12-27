using System.Windows.Automation;

namespace DanmakuLite.Controls;

internal sealed class MessageBadge : Border
{
    private readonly TextBlock _label;
    private int _wealthLevel = -1;

    private MessageBadge(string text, string foreground, string background)
    {
        _label = new TextBlock
        {
            Text = text,
            FontSize = 11,
            FontWeight = FontWeights.SemiBold,
            TextWrapping = TextWrapping.NoWrap,
            VerticalAlignment = VerticalAlignment.Center
        };
        _label.SetResourceReference(TextBlock.ForegroundProperty, foreground);
        SetResourceReference(BackgroundProperty, background);
        Child = _label;
        CornerRadius = new CornerRadius(5);
        Margin = new Thickness(0, 0, 5, 0);
        Padding = new Thickness(5, 1, 5, 1);
        VerticalAlignment = VerticalAlignment.Center;
        AutomationProperties.SetName(this, text);
    }

    internal static MessageBadge Anchor() => new("主播", "OnMint", "Mint");

    internal static MessageBadge Wealth(int level)
    {
        MessageBadge badge = new("", "Gold", "GoldPanel")
        {
            BorderThickness = new Thickness(1),
            Padding = new Thickness(4, 0, 4, 0)
        };
        badge.SetResourceReference(BorderBrushProperty, "GoldLine");
        badge.SetWealthLevel(level);
        return badge;
    }

    internal void SetWealthLevel(int level)
    {
        if (_wealthLevel == level)
        {
            return;
        }

        _wealthLevel = level;
        _label.Text = $"Lv.{level}";
        InvalidateMeasure();
        string description = $"消费等级 {level} 级";
        ToolTip = description;
        AutomationProperties.SetName(this, description);
    }

    internal static MessageBadge Event(string label, LiveEventKind? kind) =>
        kind is LiveEventKind.Guard or LiveEventKind.GuardRenew or LiveEventKind.GuardEntry
            ? new(label, "Gold", "GoldPanel") : new(label, "Mint", "AccentPanel");
}
