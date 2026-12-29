namespace DanmakuLite.Desktop.Views.Settings;

internal sealed class ColorSample : Border
{
    static ColorSample()
    {
        CornerRadiusProperty.OverrideDefaultValue<ColorSample>(new CornerRadius(10));
        PaddingProperty.OverrideDefaultValue<ColorSample>(new Thickness(12, 9));
    }

    internal ColorSample()
    {
        Bind(BackgroundProperty, this.GetResourceObservable("Surface"));
        Border badge = new()
        {
            Padding = new Thickness(4, 1),
            CornerRadius = new CornerRadius(4),
            Child = Label("SC", "OnGold", true)
        };
        badge.Bind(BackgroundProperty, badge.GetResourceObservable("Gold"));
        Border sc = new()
        {
            CornerRadius = new CornerRadius(7),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(7, 5),
            Child = Ui.Row("Auto,*,Auto", badge, Label("  风铃  祝今晚演出顺利！"), Label("¥ 30", "Gold", true))
        };
        sc.Bind(BorderBrushProperty, sc.GetResourceObservable("GoldLine"));
        sc.Bind(BackgroundProperty, sc.GetResourceObservable("GoldPanel"));
        Child = Ui.Stack(6,
            Ui.Inline(0, Label("20:08  小夏  ", "Muted"), Label("晚上好，今天唱什么？")),
            Ui.Inline(0, Label("20:09  ", "Muted"), Label("南风", "Mint"), Label(" 送出 "), Label("小花 × 3", "Mint")),
            sc);
    }

    private static TextBlock Label(string text, string key = "Ink", bool bold = false)
    {
        TextBlock label = Ui.Text(text);
        label.Bind(TextBlock.ForegroundProperty, label.GetResourceObservable(key));
        label.FontWeight = bold ? FontWeight.SemiBold : FontWeight.Normal;
        return label;
    }
}
