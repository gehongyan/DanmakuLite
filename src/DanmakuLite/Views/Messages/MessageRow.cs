using DanmakuLite.ViewModels;

namespace DanmakuLite.Views.Messages;

// 普通消息、置顶副本和单行进场提示各自拥有命中区域，不把悬停状态写进共享的消息。
internal sealed class MessageRow : DockPanel
{
    internal LiveMessage? Message => DataContext switch
    {
        ChatLine line => line.Entry.Message,
        LiveMessage preview => preview,
        _ => null
    };

    public MessageRow() => Background = Brushes.Transparent;

    internal void Highlight(bool visible)
    {
        if (visible)
        {
            SetResourceReference(BackgroundProperty, "MessageHover");
        }
        else
        {
            Background = Brushes.Transparent;
        }
    }

    protected override void OnMouseEnter(MouseEventArgs e)
    {
        base.OnMouseEnter(e);
        for (DependencyObject? node = this; node != null; node = VisualTreeHelper.GetParent(node))
        {
            if (node is FrameworkElement { ContextMenu: MessageMenu menu })
            {
                menu.Hover(this);
                return;
            }
        }
    }
}
