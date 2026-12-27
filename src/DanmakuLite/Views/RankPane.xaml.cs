namespace DanmakuLite.Views;

internal partial class RankPane : UserControl
{
    internal RankPane() => InitializeComponent();

    internal void Display(IReadOnlyList<RankEntry> ranking, bool received, bool showNickname)
    {
        Rows.ItemsSource = showNickname ? ranking : null;
        Hint.Text = !showNickname ? "已关闭昵称显示" : received ? "暂无上榜用户" : "等待高能榜推送";
        Hint.Visibility = showNickname && ranking.Count != 0 ? Visibility.Collapsed : Visibility.Visible;
    }
}
