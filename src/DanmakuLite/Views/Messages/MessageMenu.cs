using System.Windows.Automation;
using DanmakuLite.ViewModels;

namespace DanmakuLite.Views.Messages;

// 同一弹幕窗口的列表和浮窗共用一个菜单。打开时固定目标，避免滚动复用行后复制到下一条。
internal sealed class MessageMenu : ContextMenu
{
    private readonly MenuItem _copyText = new() { Header = "复制文本", Icon = "\uE8C8" };
    private readonly MenuItem _copyName = new() { Header = "复制用户昵称", Icon = "\uE77B" };
    private readonly MenuItem _copyLink = new() { Header = "复制主页链接", Icon = "\uE71B" };
    private readonly MenuItem _openProfile = new() { Header = "打开主页", Icon = "\uE8A7" };
    private string? _text;
    private string? _name;
    private string? _profile;

    internal event Action<string, string>? CopyRequested;
    internal event Action<string>? OpenRequested;

    internal MessageMenu()
    {
        SetResourceReference(StyleProperty, "ActionMenu");
        AutomationProperties.SetName(this, "消息操作");
        Items.Add(_copyText);
        Items.Add(_copyName);
        Items.Add(_copyLink);
        Items.Add(_openProfile);
        _copyText.Click += (_, _) =>
        {
            if (_text != null)
            {
                CopyRequested?.Invoke(_text, "已复制文本");
            }
        };
        _copyName.Click += (_, _) =>
        {
            if (_name != null)
            {
                CopyRequested?.Invoke(_name, "已复制用户昵称");
            }
        };
        _copyLink.Click += (_, _) =>
        {
            if (_profile != null)
            {
                CopyRequested?.Invoke(_profile, "已复制主页链接");
            }
        };
        _openProfile.Click += (_, _) =>
        {
            if (_profile != null)
            {
                OpenRequested?.Invoke(_profile);
            }
        };
    }

    internal void Attach(FrameworkElement host, ChatViewModel model)
    {
        host.ContextMenu = this;
        host.ContextMenuOpening += (_, e) =>
        {
            LiveMessage? message = host.Tag as LiveMessage
                ?? FindLine(e.OriginalSource as DependencyObject)?.Entry.Message;
            if (!Prepare(message, model.ShowNickname))
            {
                e.Handled = true;
            }
        };
    }

    private static ChatLine? FindLine(DependencyObject? source)
    {
        while (source != null)
        {
            if (source is FrameworkElement { DataContext: ChatLine line })
            {
                return line;
            }

            if (source is FrameworkContentElement { DataContext: ChatLine inline })
            {
                return inline;
            }

            source = source switch
            {
                Visual visual => VisualTreeHelper.GetParent(visual),
                FrameworkContentElement content => content.Parent,
                _ => null
            };
        }
        return null;
    }

    internal bool Prepare(LiveMessage? message, bool showNickname)
    {
        _text = message?.Kind is MessageKind.Chat or MessageKind.SuperChat
            ? showNickname ? message.Text : message.TextWithoutNames ?? message.Text : null;
        if (string.IsNullOrWhiteSpace(_text))
        {
            _text = null;
        }

        bool identify = showNickname && message is { IsAnonymous: false };
        _name = identify && !string.IsNullOrWhiteSpace(message?.Nickname) ? message.Nickname : null;
        _profile = identify && message is { UserId: > 0 }
            ? FormattableString.Invariant($"https://space.bilibili.com/{message.UserId}") : null;
        _copyText.Visibility = _text != null ? Visibility.Visible : Visibility.Collapsed;
        _copyName.Visibility = _name != null ? Visibility.Visible : Visibility.Collapsed;
        _copyLink.Visibility = _openProfile.Visibility = _profile != null ? Visibility.Visible : Visibility.Collapsed;
        return _text != null || _name != null || _profile != null;
    }

    internal void Dismiss()
    {
        IsOpen = false;
        Prepare(null, false);
    }
}
