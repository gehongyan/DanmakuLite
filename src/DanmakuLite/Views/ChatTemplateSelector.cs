using DanmakuLite.ViewModels;

namespace DanmakuLite.Views;

// 消息类型在创建后不再改变，无需在每一行绑定多个触发器再切换模板。
internal sealed class ChatTemplateSelector(ResourceDictionary resources) : DataTemplateSelector
{
    private readonly DataTemplate _chat = (DataTemplate)resources["Chat"];
    private readonly DataTemplate _gift = (DataTemplate)resources["Gift"];
    private readonly DataTemplate _superChat = (DataTemplate)resources["SuperChat"];
    private readonly DataTemplate _interaction = (DataTemplate)resources["Interaction"];
    private readonly DataTemplate _manualReadRow = (DataTemplate)resources["ManualReadRow"];
    internal Style PinnableRow { get; } = (Style)resources["PinnableRow"];

    public override DataTemplate SelectTemplate(object item, DependencyObject container) => item switch
    {
        ChatLine { CanMarkRead: true } => _manualReadRow,
        ChatLine { Kind: MessageKind.Interaction } => _interaction,
        ChatLine { Kind: MessageKind.Gift } => _gift,
        ChatLine { Kind: MessageKind.SuperChat } => _superChat,
        _ => _chat
    };
}
