namespace DanmakuLite.ViewModels.Messages;

// 打开菜单时即固定数据。容器随后被回收或换行，仍只操作点击时的那条消息。
internal readonly record struct MessageActions(string? Text, string? Nickname, string? Profile)
{
    internal static MessageActions For(LiveMessage? message, bool showNickname)
    {
        string? text = message?.Kind is MessageKind.Chat or MessageKind.SuperChat
            ? showNickname ? message.Text : message.TextWithoutNames ?? message.Text : null;
        bool identify = showNickname && message is { IsAnonymous: false };
        string? name = identify && !string.IsNullOrWhiteSpace(message?.Nickname) ? message.Nickname : null;
        string? profile = identify && message is { UserId: > 0 }
            ? FormattableString.Invariant($"https://space.bilibili.com/{message.UserId}") : null;
        return new(string.IsNullOrWhiteSpace(text) ? null : text, name, profile);
    }
}
