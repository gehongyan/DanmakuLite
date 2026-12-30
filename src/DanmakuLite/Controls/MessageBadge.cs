using System.Windows.Automation;

namespace DanmakuLite.Controls;

internal sealed class MessageBadge : Border
{
    private MessageBadge(string text, string foreground, string background)
    {
        TextBlock label = new()
        {
            Text = text,
            FontSize = 11,
            FontWeight = FontWeights.SemiBold,
            TextWrapping = TextWrapping.NoWrap,
            VerticalAlignment = VerticalAlignment.Center
        };
        label.SetResourceReference(TextBlock.ForegroundProperty, foreground);
        SetResourceReference(BackgroundProperty, background);
        Child = label;
        CornerRadius = new CornerRadius(5);
        Margin = new Thickness(0, 0, 5, 0);
        Padding = new Thickness(5, 1, 5, 1);
        VerticalAlignment = VerticalAlignment.Center;
        AutomationProperties.SetName(this, text);
    }

    internal static MessageBadge Anchor() => new("主播", "OnMint", "Mint");

    internal static MessageBadge RoomAdmin()
    {
        MessageBadge badge = new("房", "Gold", "Transparent")
        {
            Width = 17,
            Height = 17,
            Padding = new Thickness(0),
            CornerRadius = new CornerRadius(9),
            BorderThickness = new Thickness(1),
            ToolTip = "房管"
        };
        ((TextBlock)badge.Child).TextAlignment = TextAlignment.Center;
        badge.SetResourceReference(BorderBrushProperty, "Gold");
        AutomationProperties.SetName(badge, "房管");
        return badge;
    }

    internal static WealthBadge Wealth(int level) => new(level);

    internal static MessageBadge Event(string label, LiveEventKind? kind) =>
        kind is LiveEventKind.Guard or LiveEventKind.GuardRenew or LiveEventKind.GuardEntry
            ? new(label, "Gold", "GoldPanel") : new(label, "Mint", "AccentPanel");
}
