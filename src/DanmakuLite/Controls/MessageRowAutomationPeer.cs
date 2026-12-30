using System.Text;
using System.Windows.Automation.Peers;
using DanmakuLite.ViewModels;

namespace DanmakuLite.Controls;

// 每条消息作为一段可读文本。随行滚动的徽章、时间和图标不再逐个报告位置变化。
internal sealed class MessageRowAutomationPeer(object item, MessageListAutomationPeer parent)
    : ListBoxItemAutomationPeer(item, parent)
{
    private ChatViewModel? Options => (ItemsControlAutomationPeer?.Owner as MessageListBox)?.DataContext
        as ChatViewModel;

    protected override List<AutomationPeer>? GetChildrenCore()
    {
        if (Item is not ChatLine line || Options is not { } options)
        {
            return base.GetChildrenCore();
        }

        if (!line.CanMarkRead && !options.ShowMessagePins)
        {
            return null;
        }

        // 保留可操作的已读、置顶按钮，沿用 WPF 原生的选择与虚拟化支持。
        return base.GetChildrenCore()?.FindAll(peer => peer is ButtonAutomationPeer);
    }

    protected override string GetNameCore()
    {
        // WPF 回收容器时会替换 Item，不能在构造时捕获旧用户或旧消息。
        if (Item is not ChatLine line || Options is not { } options)
        {
            return base.GetNameCore();
        }

        StringBuilder text = new();
        AppendSender(text, line, options);
        if (line.Kind == MessageKind.Gift)
        {
            AppendGift(text, line, options);
        }
        else
        {
            AppendMessage(text, line, options);
        }

        return text.ToString();
    }

    private static void AppendSender(StringBuilder text, ChatLine line, ChatViewModel options)
    {
        if (options.ShowTime)
        {
            text.Append(line.Time).Append(' ');
        }

        if (line.IsPinned && options.ShowMessagePins)
        {
            text.Append("已置顶 ");
        }

        if (line.IsAnchor)
        {
            text.Append("主播 ");
        }

        if (line.Kind == MessageKind.Interaction)
        {
            text.Append(line.EventLabel).Append(' ');
        }

        if (options.ShowWealthLevel && line.WealthLevel > 0)
        {
            text.Append("消费等级 ").Append(line.WealthLevel).Append(' ');
        }

        if (options.ShowMedals && line.Medal is { } medal)
        {
            if (options.ShowGuardIcon)
            {
                text.Append(medal.GuardLevel switch { 1 => "总督 ", 2 => "提督 ", 3 => "舰长 ", _ => "" });
            }

            text.Append(medal.Name).Append(' ');
            if (options.ShowMedalLevel)
            {
                text.Append(medal.Level).Append(" 级 ");
            }
        }

        if (options.ShowRoomAdmin && line.IsRoomAdmin)
        {
            text.Append("房管 ");
        }
        if (options.ShowUserTitle && line.Title != null)
        {
            text.Append(line.Title.Name).Append(' ');
        }

        if (options.ShowNickname && line.Nickname.Length > 0)
        {
            text.Append(line.Nickname).Append(' ');
        }
    }

    private static void AppendGift(StringBuilder text, ChatLine line, ChatViewModel options)
    {
        text.Append("送出 ").Append(line.Text);
        if (options.ShowGiftCount)
        {
            text.Append(' ').Append(line.Count);
        }

        if (options.ShowGiftPrice && line.GiftPrice is { } amount)
        {
            text.Append(' ').Append(amount);
        }

        if (options.ShowBlindBox && line.BoxSource is { } box)
        {
            text.Append(' ').Append(box);
            if (options.ShowGiftPrice && line.BoxPrice is { } price)
            {
                text.Append(' ').Append(price);
            }
        }
    }

    private static void AppendMessage(StringBuilder text, ChatLine line, ChatViewModel options)
    {
        if (line.Kind == MessageKind.SuperChat)
        {
            if (options.ShowSuperChatLabel)
            {
                text.Append("SC ");
            }

            if (options.ShowSuperChatPrice)
            {
                text.Append(line.Price).Append(' ');
            }
        }

        if (line.Translation == null || line.ShowOriginal)
        {
            text.Append(options.ShowNickname ? line.Text : line.TextWithoutNames);
        }

        if (line.Translation != null)
        {
            text.Append(" 译文 ").Append(line.Translation);
        }
    }
}
