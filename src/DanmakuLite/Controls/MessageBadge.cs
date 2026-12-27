using System.Windows.Automation;

namespace DanmakuLite.Controls;

internal sealed class MessageBadge : Border
{
    private MessageBadge(string text, string foreground, string background, string? description = null)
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
        ToolTip = description;
        AutomationProperties.SetName(this, description ?? text);
    }

    internal static MessageBadge Anchor() => new("主播", "OnMint", "Mint");

    internal static MessageBadge Wealth(int level)
    {
        MessageBadge badge = new($"Lv.{level}", "Gold", "GoldPanel", $"消费等级 {level} 级")
        {
            BorderThickness = new Thickness(1),
            Padding = new Thickness(4, 0, 4, 0)
        };
        badge.SetResourceReference(BorderBrushProperty, "GoldLine");
        return badge;
    }

    internal static MessageBadge Event(string label, LiveEventKind? kind) =>
        kind is LiveEventKind.Guard or LiveEventKind.GuardRenew or LiveEventKind.GuardEntry
            ? new(label, "Gold", "GoldPanel") : new(label, "Mint", "AccentPanel");
}
