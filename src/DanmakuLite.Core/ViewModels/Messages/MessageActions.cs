namespace DanmakuLite.ViewModels.Messages;

// 打开菜单时即固定数据。容器随后被回收或换行，仍只操作点击时的那条消息。
internal readonly record struct MessageActions(string? Text, string? Nickname, string? Profile)
{
    // 悬停只检查是否有可用操作，真正打开菜单时才拼接主页链接。
    internal static bool CanOpen(LiveMessage? message, bool showNickname)
    {
        (string? text, string? name, long userId) = Resolve(message, showNickname);
        return text != null || name != null || userId > 0;
    }

    internal static MessageActions For(LiveMessage? message, bool showNickname)
    {
        (string? text, string? name, long userId) = Resolve(message, showNickname);
        string? profile = userId > 0 ? FormattableString.Invariant($"https://space.bilibili.com/{userId}") : null;
        return new(text, name, profile);
    }

    private static (string? Text, string? Name, long UserId) Resolve(LiveMessage? message, bool showNickname)
    {
        string? text = message?.Kind is MessageKind.Chat or MessageKind.SuperChat
            ? showNickname ? message.Text : message.TextWithoutNames ?? message.Text : null;
        LiveMessage? sender = showNickname && message is { IsAnonymous: false } ? message : null;
        string? name = string.IsNullOrWhiteSpace(sender?.Nickname) ? null : sender.Nickname;
        return (string.IsNullOrWhiteSpace(text) ? null : text, name, sender?.UserId ?? 0);
    }
}
