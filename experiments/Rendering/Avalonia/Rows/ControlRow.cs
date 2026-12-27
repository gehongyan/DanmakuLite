using Avalonia;
using Avalonia.Controls;
using DanmakuLite.Bilibili.Messages;

namespace RenderLab.AvaloniaApp;

// 与 WPF 的模板选择规则一致，容器复用时只在消息类别变化后替换模板。
internal sealed class ControlRow : Decorator
{
    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (DataContext is not TimelineEntry entry)
        {
            Child = null;
            return;
        }

        LiveMessage message = entry.Message;
        if (message.Kind is MessageKind.Gift or MessageKind.SuperChat)
        {
            if (Child is not MessageCard card || card.Kind != message.Kind)
            {
                card = new MessageCard(message.Kind);
                Child = card;
            }

            card.Update(message);
        }
        else
        {
            if (Child is not MessageInlines line)
            {
                line = new MessageInlines(MessageKind.Chat) { Margin = new Thickness(2, 3, 5, 3) };
                Child = line;
            }

            line.Update(message);
        }
    }
}
