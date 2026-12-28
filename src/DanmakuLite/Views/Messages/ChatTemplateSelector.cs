using DanmakuLite.ViewModels;

namespace DanmakuLite.Views.Messages;

// 消息类型在创建后不再改变，无需在每一行绑定多个触发器再切换模板。
internal sealed class ChatTemplateSelector : DataTemplateSelector
{
    public required DataTemplate Chat { get; init; }
    public required DataTemplate Gift { get; init; }
    public required DataTemplate SuperChat { get; init; }
    public required DataTemplate Interaction { get; init; }
    public required DataTemplate ManualReadRow { get; init; }
    public required Style PlainRow { get; init; }
    public required Style PinnableRow { get; init; }

    public override DataTemplate SelectTemplate(object? item, DependencyObject container) => item switch
    {
        ChatLine { CanMarkRead: true } => ManualReadRow,
        ChatLine { Kind: MessageKind.Interaction } => Interaction,
        ChatLine { Kind: MessageKind.Gift } => Gift,
        ChatLine { Kind: MessageKind.SuperChat } => SuperChat,
        _ => Chat
    };
}
