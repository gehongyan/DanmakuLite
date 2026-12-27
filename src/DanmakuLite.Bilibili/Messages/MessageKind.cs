namespace DanmakuLite.Bilibili.Messages;

/// <summary>决定时间线处理方式的消息大类。</summary>
public enum MessageKind
{
    /// <summary>文字或表情包弹幕。</summary>
    Chat,
    /// <summary>赠送礼物。</summary>
    Gift,
    /// <summary>醒目留言。</summary>
    SuperChat,
    /// <summary>醒目留言撤回通知。</summary>
    SuperChatDelete,
    /// <summary>用户互动或房间事件。</summary>
    Interaction,
    /// <summary>房间统计或榜单快照。</summary>
    Statistic,
    /// <summary>普通弹幕撤回通知。</summary>
    ChatRecall
}
