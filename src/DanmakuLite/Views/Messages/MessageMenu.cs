using System.Windows.Automation;
using DanmakuLite.ViewModels;
using DanmakuLite.ViewModels.Messages;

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
    private readonly ChatViewModel _model;
    private MessageRow? _row;
    private LiveMessage? _target;

    internal event Action<string, string>? CopyRequested;
    internal event Action<string>? OpenRequested;

    internal MessageMenu(ChatViewModel model)
    {
        _model = model;
        SetResourceReference(StyleProperty, "ActionMenu");
        Closed += (_, _) =>
        {
            _target = null;
            Track(_row is { IsMouseOver: true } ? _row : null);
        };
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

    internal void Attach(FrameworkElement host)
    {
        host.ContextMenu = this;
        host.ContextMenuOpening += OnMenuOpening;
    }

    private void OnMenuOpening(object sender, ContextMenuEventArgs e)
    {
        if (!PrepareFor(e.OriginalSource as DependencyObject))
        {
            e.Handled = true;
        }
    }

    internal bool PrepareFor(DependencyObject? source)
    {
        MessageRow? row = FindRow(source);
        LiveMessage? message = row?.Message;
        if (!Prepare(message, _model.ShowNickname))
        {
            return false;
        }

        _target = message;
        Track(row);
        return true;
    }

    private static MessageRow? FindRow(DependencyObject? source)
    {
        while (source != null)
        {
            if (source is MessageRow row)
            {
                return row;
            }

            source = source switch
            {
                Visual visual => VisualTreeHelper.GetParent(visual),
                ContentElement content => ContentOperations.GetParent(content)
                    ?? (content as FrameworkContentElement)?.Parent,
                _ => null
            };
        }
        return null;
    }

    internal void Hover(MessageRow row)
    {
        if (_target == null)
        {
            Track(row);
        }
    }

    // 只监听指针或菜单命中的一行。列表回收容器时，不让新消息继承旧菜单的提示。
    private void Track(MessageRow? row)
    {
        if (_row != row)
        {
            if (_row != null)
            {
                _row.MouseLeave -= OnRowLeave;
                _row.DataContextChanged -= OnRowChanged;
                _row.Unloaded -= OnRowUnloaded;
                _row.Highlight(false);
            }
            _row = row;
            if (row != null)
            {
                row.MouseLeave += OnRowLeave;
                row.DataContextChanged += OnRowChanged;
                row.Unloaded += OnRowUnloaded;
            }
        }
        RefreshHighlight();
    }

    private void RefreshHighlight()
    {
        if (_row == null)
        {
            return;
        }
        bool highlight = _target != null
            ? ReferenceEquals(_target, _row.Message)
            : MessageActions.CanOpen(_row.Message, _model.ShowNickname);
        _row.Highlight(highlight);
    }

    private void OnRowChanged(object sender, DependencyPropertyChangedEventArgs e) => RefreshHighlight();

    private void OnRowUnloaded(object sender, RoutedEventArgs e) => Track(null);

    private void OnRowLeave(object sender, MouseEventArgs e)
    {
        if (_target == null)
        {
            Track(null);
        }
    }

    internal bool Prepare(LiveMessage? message, bool showNickname)
    {
        (_text, _name, _profile) = MessageActions.For(message, showNickname);
        _copyText.Visibility = _text != null ? Visibility.Visible : Visibility.Collapsed;
        _copyName.Visibility = _name != null ? Visibility.Visible : Visibility.Collapsed;
        _copyLink.Visibility = _openProfile.Visibility = _profile != null ? Visibility.Visible : Visibility.Collapsed;
        return _text != null || _name != null || _profile != null;
    }

    internal void Dismiss()
    {
        IsOpen = false;
        _target = null;
        Track(null);
        Prepare(null, false);
    }
}
