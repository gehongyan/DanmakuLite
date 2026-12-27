using System.Windows.Automation;

namespace DanmakuLite.Controls;

/// <summary>带未读计数的消息分类标签。</summary>
public sealed class MessageTab : RadioButton
{
    /// <summary>标识 <see cref="Unread"/> 依赖属性。</summary>
    public static readonly DependencyProperty UnreadProperty =
        DependencyProperty.Register(nameof(Unread), typeof(int), typeof(MessageTab),
            new FrameworkPropertyMetadata(0, FrameworkPropertyMetadataOptions.AffectsMeasure));

    /// <summary>当前标签的未读消息数量。</summary>
    public int Unread
    {
        get => (int)GetValue(UnreadProperty);
        internal set
        {
            if (Unread == value)
            {
                return;
            }

            SetValue(UnreadProperty, value);
            AutomationProperties.SetItemStatus(this, value > 0 ? $"{value} 条未读" : "");
        }
    }
}
