namespace DanmakuLite.Desktop.Views.Workspace;

internal sealed class GroupTab : UserControl
{
    private readonly Button _button;
    private readonly TextBlock _badge = Ui.Text("");
    private readonly Border _count;
    private readonly Border _underline;
    private readonly bool _single;
    private int _unread = -1;
    private bool _selected;

    internal FeedGroup Group { get; }

    internal GroupTab(FeedGroup group, string name, bool single, Action<FeedGroup> select)
    {
        Group = group;
        _single = single;
        _button = Ui.Button(name, () => select(group));
        _button.Padding = new Thickness(single ? 8 : 6, 1);
        _button.Height = _button.MinHeight = single ? 32 : 24;
        _button.FontSize = single ? 13 : 12;
        _button.Classes.Set("soft", !single);
        _button.VerticalAlignment = VerticalAlignment.Center;
        _button.HorizontalAlignment = HorizontalAlignment.Stretch;
        _underline = new Border { Height = 2, IsVisible = false, CornerRadius = new CornerRadius(1) };
        _underline.Bind(Border.BackgroundProperty, _underline.GetResourceObservable("Mint"));
        _badge.FontSize = 10;
        _badge.FontWeight = FontWeight.Bold;
        _badge.TextAlignment = TextAlignment.Center;
        _badge.Bind(TextBlock.ForegroundProperty, _badge.GetResourceObservable("OnMint"));
        _count = new Border
        {
            CornerRadius = new CornerRadius(9),
            Padding = new Thickness(3, 0),
            Height = 16,
            MinWidth = 16,
            Margin = new Thickness(4, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Child = _badge,
            IsVisible = false
        };
        _count.Bind(Border.BackgroundProperty, _count.GetResourceObservable("Mint"));
        _button.Content = Ui.Inline(0, Ui.Text(name), _count);
        Content = Ui.Rows("*,Auto", _button, _underline);
        Ui.Hint(_button, single ? $"{name} · 右键管理" : $"{name} · 拖动拆分，右键管理");
    }

    internal void Update(bool selected, int unread)
    {
        if (_single && _selected != selected)
        {
            _selected = selected;
            _button.Classes.Set("link", selected);
            _button.FontWeight = selected ? FontWeight.SemiBold : FontWeight.Normal;
            _underline.IsVisible = selected;
            if (selected)
            {
                Dispatcher.UIThread.Post(() => this.BringIntoView(), DispatcherPriority.Loaded);
            }
        }
        if (_single && _unread != unread)
        {
            _unread = unread;
            _count.IsVisible = unread > 0;
            _badge.Text = unread > 99 ? "99+" : unread.ToString();
        }
    }
}
