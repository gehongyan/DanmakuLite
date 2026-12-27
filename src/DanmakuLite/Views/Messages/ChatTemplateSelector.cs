using DanmakuLite.Themes;
using DanmakuLite.ViewModels;

namespace DanmakuLite.Views.Messages;

// 消息类型在创建后不再改变，无需在每一行绑定多个触发器再切换模板。
internal sealed class ChatTemplateSelector(ResourceDictionary resources) : DataTemplateSelector
{
    private readonly DataTemplate _chat = resources.Require<DataTemplate>("Chat");
    private readonly DataTemplate _gift = resources.Require<DataTemplate>("Gift");
    private readonly DataTemplate _superChat = resources.Require<DataTemplate>("SuperChat");
    private readonly DataTemplate _interaction = resources.Require<DataTemplate>("Interaction");
    private readonly DataTemplate _manualReadRow = resources.Require<DataTemplate>("ManualReadRow");
    internal Style PinnableRow { get; } = resources.Require<Style>("PinnableRow");

    public override DataTemplate SelectTemplate(object? item, DependencyObject container) => item switch
    {
        ChatLine { CanMarkRead: true } => _manualReadRow,
        ChatLine { Kind: MessageKind.Interaction } => _interaction,
        ChatLine { Kind: MessageKind.Gift } => _gift,
        ChatLine { Kind: MessageKind.SuperChat } => _superChat,
        _ => _chat
    };
}
