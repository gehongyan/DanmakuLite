using System.Globalization;
using Avalonia.Automation;

namespace DanmakuLite.Desktop.Views.Settings;

internal sealed class ContrastSample : Control
{
    internal bool ShowOutline { get; set; }

    internal ContrastSample()
    {
        AutomationProperties.SetName(this, "深浅背景弹幕预览");
        Width = 65;
        Height = 17;
    }

    public override void Render(DrawingContext context)
    {
        Palette colors = Palette.Current;
        FormattedText text = new("弹幕　弹幕", CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
            new Typeface("Microsoft YaHei UI"), 13, colors.Mint);
        if (ShowOutline && text.BuildGeometry(default) is { } geometry)
        {
            context.DrawGeometry(null, new Pen(colors.Light ? Brushes.White : Brushes.Black, 2), geometry);
        }
        context.DrawText(text, default);
    }
}
