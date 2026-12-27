using System.Windows.Automation;
using DanmakuLite.ViewModels.Rankings;

namespace DanmakuLite.Views.Workspace;

internal partial class RankPane
{
    private readonly RankListViewModel _list;
    private bool _detached;

    internal RankPane(RankListViewModel list)
    {
        _list = list;
        InitializeComponent();
        AutomationProperties.SetName(Rows, list.IsAudience ? "房间观众贡献榜" : "大航海成员");
        if (!list.IsAudience)
        {
            Period.Visibility = Visibility.Visible;
            Metric.Visibility = Visibility.Collapsed;
        }

        _list.Changed += Display;
        IsVisibleChanged += VisibilityChanged;
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
        Display();
    }

    internal void Detach()
    {
        if (_detached)
        {
            return;
        }

        _detached = true;
        _list.Changed -= Display;
        IsVisibleChanged -= VisibilityChanged;
        Loaded -= OnLoaded;
        Unloaded -= OnUnloaded;
        _ = _list.SetVisibleAsync(false);
        Rows.ItemsSource = null;
    }

    private void VisibilityChanged(object sender, DependencyPropertyChangedEventArgs e) =>
        _ = _list.SetVisibleAsync(IsLoaded && IsVisible);

    private void OnLoaded(object sender, RoutedEventArgs e) => _ = _list.SetVisibleAsync(IsVisible);

    private void OnUnloaded(object sender, RoutedEventArgs e) => _ = _list.SetVisibleAsync(false);

    private void RefreshClick(object sender, RoutedEventArgs e) => _ = _list.RefreshAsync();

    private void MoreClick(object sender, RoutedEventArgs e) => _ = _list.LoadMoreAsync();

    private void PeriodChanged(object sender, RoutedEventArgs e)
    {
        if (e.OriginalSource is RadioButton { Tag: RoomRankKind kind })
        {
            _ = _list.SelectAsync(kind);
        }
    }

    private void RowsScrolled(object sender, ScrollChangedEventArgs e)
    {
        // 只有向下浏览接近底部时翻页，初次加载、增高面板和追加结果都不连带拉取后续页。
        if (e.VerticalChange > 0 && e.ExtentHeightChange == 0 && e.ViewportHeightChange == 0
            && e.OriginalSource is ScrollViewer scroll && scroll.ScrollableHeight - scroll.VerticalOffset < 24)
        {
            _ = _list.LoadMoreAsync();
        }
    }

    private void Display()
    {
        if (!_list.IsAudience)
        {
            RadioButton selected = Period.Children.OfType<RadioButton>().Single(item => Equals(item.Tag, _list.Kind));
            selected.IsChecked = true;
        }

        IReadOnlyList<RankEntry>? items = _list.Items;
        if (!ReferenceEquals(Rows.ItemsSource, items))
        {
            Rows.ItemsSource = items;
        }

        int count = items?.Count ?? 0;
        string number = _list.Total is { } total ? $"{count} / {total}" : $"{count}";
        string title = _list.Total == null && count > 0 ? "实时摘要" : "房间观众";
        Summary.Text = _list.IsAudience ? $"{title}  {number}" : number;
        Summary.ToolTip = _list.Total is { } n ? $"已列出 {count} 人，平台统计 {n} 人" : $"已列出 {count} 人";
        RefreshList.IsEnabled = _list.CanFetch && !_list.IsLoading;
        Period.IsEnabled = _list.CanFetch;
        More.Visibility = _list.CanLoadMore ? Visibility.Visible : Visibility.Collapsed;
        More.IsEnabled = !_list.IsLoading;
        Hint.Text = _list.Hint;
        Hint.Visibility = count == 0 ? Visibility.Visible : Visibility.Collapsed;
        Status.Text = _list.Error ?? "";
        Status.ToolTip = Status.Text;
        Status.Visibility = count > 0 && Status.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    }
}
