namespace DanmakuLite.Views.Workspace;

internal partial class RankPane
{
    private IReadOnlyList<RankEntry>? _displayed;
    private string? _emptyHint;

    internal RankPane() => InitializeComponent();

    internal void Display(IReadOnlyList<RankEntry> ranking, bool received, bool showNickname)
    {
        // 其他统计项可能频繁刷新。只在只读快照或空列表提示变化时更新榜单控件。
        IReadOnlyList<RankEntry>? items = showNickname ? ranking : null;
        string hint = !showNickname ? "已关闭昵称显示" : received ? "暂无上榜用户" : "等待高能榜推送";
        if (ReferenceEquals(_displayed, items) && _emptyHint == hint)
        {
            return;
        }

        _displayed = items;
        _emptyHint = hint;
        Rows.ItemsSource = items;
        Hint.Text = hint;
        Hint.Visibility = items is { Count: > 0 } ? Visibility.Collapsed : Visibility.Visible;
    }
}
