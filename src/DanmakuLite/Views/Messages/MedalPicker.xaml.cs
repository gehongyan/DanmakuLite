using DanmakuLite.Controls;
using DanmakuLite.Presentation;
using DanmakuLite.Services.Rooms;

namespace DanmakuLite.Views.Messages;

internal partial class MedalPicker
{
    private readonly MedalSelection _medals;
    private readonly ComposerPanelModel _panel;
    private RoomMedals? _current;

    internal MedalPicker(MedalSelection medals, ComposerPanelModel panel)
    {
        _medals = medals;
        _panel = panel;
        InitializeComponent();
        Items.DataContext = medals;
        Items.ItemsSource = medals.Visible;
        Search.ContextMenu = new DraftEditMenu(Search, "编辑灯牌搜索");
        SearchHint.Text = ComposerPanelModel.SearchHint;
        Search.Text = medals.Query;
    }

    internal void Refresh()
    {
        if (_current != _medals.Current || Current.Content == null)
        {
            _current = _medals.Current;
            Current.Content = _current?.Display is { } display ? new MedalBadge(display)
                : _current == null ? "暂未获取" : "未展示";
        }

        Catalog.Visibility = _medals.Restriction == null ? Visibility.Visible : Visibility.Collapsed;
        SearchHint.Visibility = Search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        ClearSearch.Visibility = Search.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        Items.IsEnabled = _medals.CanChange || _medals.LoadingMore;
        Empty.Text = _medals.EmptyHint;
        Empty.Visibility = Empty.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    private void Scrolled(object sender, ScrollChangedEventArgs e)
    {
        if (e.VerticalChange > 0 && e.ViewportHeightChange == 0 && e.ExtentHeightChange == 0)
        {
            _panel.Scrolled(e.ExtentHeight - e.ViewportHeight - e.VerticalOffset);
        }
    }

    private void QueryChanged(object sender, TextChangedEventArgs e)
    {
        // 弹窗向上展开时保持结果区高度，避免输入框跟着筛选结果跳动。
        if (Search.Text.Length == 0)
        {
            Results.MinHeight = 0;
        }
        else if (_medals.Query.Length == 0)
        {
            Results.MinHeight = Results.ActualHeight;
        }
        _medals.Search(Search.Text);
        if (Items.Items.Count > 0)
        {
            Items.ScrollIntoView(Items.Items[0]);
        }
    }

    private void ClearQuery(object sender, RoutedEventArgs e)
    {
        Search.Clear();
        Search.Focus();
    }
}
