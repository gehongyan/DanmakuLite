using Avalonia.Automation;

namespace DanmakuLite.Desktop.Views.Settings;

internal sealed class ContrastSample : OverlayText
{
    static ContrastSample()
    {
        WidthProperty.OverrideDefaultValue<ContrastSample>(65);
        HeightProperty.OverrideDefaultValue<ContrastSample>(17);
    }

    internal ContrastSample()
    {
        Text = "弹幕　弹幕";
        Classes.Add("mint");
        AutomationProperties.SetName(this, "深浅背景弹幕预览");
    }
}
