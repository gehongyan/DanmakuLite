using System.Collections.ObjectModel;
using DanmakuLite.Models;
using DanmakuLite.Shell;
using DanmakuLite.ViewModels;
using DanmakuLite.ViewModels.Rooms;

namespace DanmakuLite.Views;

/// <summary>展示关注列表并按房间号或关键词选择直播间。</summary>
public partial class RoomsView : IRoomPicker
{
    private readonly RoomBrowser _browser = new();
    private ScrollViewer? _scroll;
    private bool _active;
    private bool _busy;
    private Version? _updateVersion;
    private Version? _deferredVersion;

    internal TimeSpan SearchDelay { init => _browser.SearchDelay = value; }
    internal TimeSpan FollowingDelay { init => _browser.FollowingDelay = value; }

    /// <summary>用户选择房间时传递待解析的房间号。</summary>
    public event Action<long>? Selected;
    /// <summary>用户请求扫码登录时触发。</summary>
    public event Action? RequestLogin;
    /// <summary>读取关注列表时发现登录已失效。</summary>
    public event Action? SessionExpired;
    /// <summary>房间的组内置顶状态发生变化。</summary>
    public event Action? FavoritesChanged;
    internal event Action? UpdateRequested;

    /// <summary>创建选房页和搜索控件。</summary>
    public RoomsView()
    {
        InitializeComponent();
        _browser.Changed += UpdateSummary;
        _browser.Failed += Error;
        _browser.SessionExpired += () => SessionExpired?.Invoke();
    }

    internal void ShowUpdate(Version? version, bool busy = false)
    {
        _updateVersion = version;
        UpdateTitle.Text = version == null ? "" : $"发现新版 v{version}";
        UpdateBanner.Visibility = version != null && version != _deferredVersion
            ? Visibility.Visible
            : Visibility.Collapsed;
        UpdateNow.IsEnabled = !busy && version != null;
    }

    private void UpdateNowClick(object sender, RoutedEventArgs e) => UpdateRequested?.Invoke();

    private void UpdateLaterClick(object sender, RoutedEventArgs e)
    {
        _deferredVersion = _updateVersion;
        UpdateBanner.Visibility = Visibility.Collapsed;
        Query.Focus();
    }

    internal void Open(IRoomDirectory client, AppSettings settings, Account? account, long current, bool restoring,
        bool keepQuery = false)
    {
        string query = keepQuery ? Query.Text : "";
        _active = false;
        _browser.Open(client, settings, account, current);
        Query.Text = query;
        Query.CaretIndex = query.Length;
        _active = true;
        GuestTitle.Text = restoring ? "正在恢复登录状态…" : "登录后查看正在直播的关注";
        Login.IsEnabled = !restoring;
        SetBusy(false);
        ShowQuery();
        Query.Focus();
    }

    /// <summary>取消未完成的关注列表查询，保留已加载结果。</summary>
    public void StopLoading() => _browser.StopLoading();

    /// <summary>停止查询并清空当前账号的选择、列表和搜索条件。</summary>
    public void Reset()
    {
        _active = false;
        _browser.Reset();
        Query.Clear();
        Matches.ItemsSource = null;
    }

    /// <summary>在确认直播间期间暂停选房操作。</summary>
    /// <param name="busy">是否正在确认房间。</param>
    public void SetBusy(bool busy)
    {
        _busy = busy;
        if (busy && _browser.Loading)
        {
            StopLoading();
            UpdateSummary();
        }
        Query.IsEnabled = ClearQuery.IsEnabled = Go.IsEnabled = !busy;
        Refresh.IsEnabled = LoadMore.IsEnabled = !busy && !_browser.Loading;
        Error(busy ? "正在确认直播间…" : null);
    }

    /// <summary>更新选房页的状态提示。</summary>
    /// <param name="text">提示内容，空值表示隐藏。</param>
    /// <param name="relogin">是否同时提供扫码登录入口。</param>
    public void Error(string? text, bool relogin = false)
    {
        ErrorText.Text = text;
        ErrorText.Visibility = string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
        ReLogin.Content = !_browser.SignedIn ? "扫码登录" : "重新扫码登录";
        ReLogin.Visibility = relogin ? Visibility.Visible : Visibility.Collapsed;
        if (relogin)
        {
            LoadMore.Visibility = Visibility.Collapsed;
        }
    }

    private void ShowQuery(bool refresh = false)
    {
        Error(null);
        NoResults.Visibility = Visibility.Collapsed;
        _browser.Find(Query.Text, refresh);
        Guest.Visibility = _browser.Guest ? Visibility.Visible : Visibility.Collapsed;
        if (_browser.Hint is { } hint)
        {
            ShowHint(hint);
        }

        Matches.ItemsSource = _browser.Listing?.Items;
        Matches.Visibility = Summary.Visibility = _browser.Listing == null ? Visibility.Collapsed : Visibility.Visible;
        _scroll?.ScrollToTop();
    }

    private void LoadPage()
    {
        if (!_busy && !_browser.Loading)
        {
            Error(null);
            _ = _browser.LoadPageAsync();
        }
    }

    private void ShowHint(string text)
    {
        NoResults.Text = text;
        NoResults.Visibility = Visibility.Visible;
    }

    private void UpdateSummary()
    {
        bool loading = _browser.Loading;
        bool background = loading && _browser.Listing is { NeedsMoreLive: true };
        bool more = _browser.HasMore && ReLogin.Visibility != Visibility.Visible;
        LoadMore.Visibility = more ? Visibility.Visible : Visibility.Collapsed;
        LoadMore.IsEnabled = !loading && !_busy;
        Refresh.IsEnabled = (!loading || background) && !_busy;
        if (_browser.Listing == null)
        {
            return;
        }

        ObservableCollection<RoomItem> items = _browser.Listing.Items;
        CountLabel.Text = _browser.Listing.IsSearch ? $"全站搜索  ·  {items.Count} 个结果"
            : $"关注已加载 {items.Count}  ·  直播中 {_browser.Listing.LiveCount}";
        if (loading && !background)
        {
            CountLabel.Text += "  ·  加载中…";
        }

        if (!loading && items.Count == 0 && ErrorText.Visibility != Visibility.Visible)
        {
            ShowHint(_browser.Listing.IsSearch ? "未找到匹配的主播或直播间" : "暂无关注的直播间");
        }
        else
        {
            NoResults.Visibility = Visibility.Collapsed;
        }
    }

    private void MatchesScrolled(object sender, ScrollChangedEventArgs e)
    {
        if (e.OriginalSource is not ScrollViewer scroll)
        {
            return;
        }

        _scroll = scroll;
        // 只响应向下滚动。追加列表或改变窗口高度时，不能自动把后续页全部拉完。
        if (LoadMore.Visibility == Visibility.Visible && e.VerticalChange > 0
            && e.ExtentHeightChange == 0 && e.ViewportHeightChange == 0
            && scroll.ScrollableHeight - e.VerticalOffset <= 80)
        {
            LoadPage();
        }
    }

    private void MatchesMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (LoadMore.Visibility == Visibility.Visible && e.Delta < 0 && _scroll != null
            && _scroll.VerticalOffset >= _scroll.ScrollableHeight)
        {
            LoadPage();
        }
    }

    private void QueryChanged(object sender, TextChangedEventArgs e)
    {
        Hint.Visibility = Query.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        ClearQuery.Visibility = Query.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        if (_active)
        {
            ShowQuery();
        }
    }

    private void ClearClick(object sender, RoutedEventArgs e)
    {
        Query.Clear();
        Query.Focus();
    }

    private void QueryKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter)
        {
            return;
        }

        e.Handled = true;
        if (!e.IsRepeat)
        {
            GoClick(sender, e);
        }
    }

    private void GoClick(object sender, RoutedEventArgs e)
    {
        if (_busy)
        {
            return;
        }

        if (_browser.Resolve(Query.Text) is long id)
        {
            Selected?.Invoke(id);
        }
        else if (_browser.Listing is not { IsSearch: true })
        {
            Error("请输入有效的房间号、直播间链接或关键词");
        }
    }

    private void ChooseRoom(object sender, RoutedEventArgs e)
    {
        if (!_busy && sender is Button { DataContext: RoomItem item })
        {
            Selected?.Invoke(item.Room.RoomId);
        }
    }

    private void StarClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: RoomItem item })
        {
            return;
        }

        _browser.ToggleFavorite(item.Room.RoomId);
        FavoritesChanged?.Invoke();
    }

    private void LoginClick(object sender, RoutedEventArgs e) => RequestLogin?.Invoke();
    private void RefreshClick(object sender, RoutedEventArgs e) => ShowQuery(refresh: true);
    private void LoadMoreClick(object sender, RoutedEventArgs e) => LoadPage();
}
