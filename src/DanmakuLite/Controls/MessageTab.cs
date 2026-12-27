using System.Windows.Automation;

namespace DanmakuLite.Controls;

public sealed class MessageTab : RadioButton
{
    public static readonly DependencyProperty UnreadProperty =
        DependencyProperty.Register(nameof(Unread), typeof(int), typeof(MessageTab),
            new FrameworkPropertyMetadata(0, FrameworkPropertyMetadataOptions.AffectsMeasure));

    public int Unread
    {
        get => (int)GetValue(UnreadProperty);
        internal set
        {
            if (Unread == value) return;
            SetValue(UnreadProperty, value);
            AutomationProperties.SetItemStatus(this, value > 0 ? $"{value} 条未读" : "");
        }
    }
}
