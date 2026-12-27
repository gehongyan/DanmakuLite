using System.Collections.ObjectModel;
using DanmakuLite.Bilibili.Rooms;
using DanmakuLite.Models;
using DanmakuLite.ViewModels;
using DanmakuLite.ViewModels.Rooms;

namespace DanmakuLite.Views;

/// <summary>展示关注列表并按房间号或关键词选择直播间。</summary>
public partial class RoomsView
{
    private RoomListing _following = new();
    private RoomListing? _listing;
    private AppSettings _settings = new();
    private CancellationTokenSource? _loading;
    private IRoomDirectory? _client;
    private ScrollViewer? _scroll;
    private long _current;
    private long _owner;
    private DateTime _lastRefresh;
    private bool _busy;
    private Version? _updateVersion;
    private Version? _deferredVersion;

    internal TimeSpan SearchDelay { get; init; } = TimeSpan.FromMilliseconds(350);
    internal TimeSpan FollowingDelay { get; init; } = TimeSpan.FromMilliseconds(300);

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
    public RoomsView() => InitializeComponent();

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
        StopLoading();
        _client = null;
        _settings = settings;
        _current = current;
        long owner = account?.UserId ?? 0;
        if (_owner != owner || DateTime.UtcNow - _lastRefresh > TimeSpan.FromMinutes(1))
        {
            _following = new();
        }

        _owner = owner;
        Query.Text = query;
        Query.CaretIndex = query.Length;
        _client = client;
        GuestTitle.Text = restoring ? "正在恢复登录状态…" : "登录后查看正在直播的关注";
        Login.IsEnabled = !restoring;
        SetBusy(false);
        ShowQuery();
        Query.Focus();
    }

    /// <summary>取消未完成的关注列表查询，保留已加载结果。</summary>
    public void StopLoading()
    {
        _loading?.Cancel();
        _loading = null;
    }

    /// <summary>停止查询并清空当前账号的选择、列表和搜索条件。</summary>
    public void Reset()
    {
        StopLoading();
        _client = null;
        _listing = null;
        _following = new();
        Query.Clear();
        Matches.ItemsSource = null;
        _owner = 0;
        _lastRefresh = default;
    }

    /// <summary>在确认直播间期间暂停选房操作。</summary>
    /// <param name="busy">是否正在确认房间。</param>
    public void SetBusy(bool busy)
    {
        _busy = busy;
        if (busy && _loading != null)
        {
            StopLoading();
            UpdateSummary();
        }
        Query.IsEnabled = ClearQuery.IsEnabled = Go.IsEnabled = !busy;
        Refresh.IsEnabled = LoadMore.IsEnabled = !busy && _loading == null;
        Error(busy ? "正在确认直播间…" : null);
    }

    /// <summary>更新选房页的状态提示。</summary>
    /// <param name="text">提示内容，空值表示隐藏。</param>
    /// <param name="relogin">是否同时提供扫码登录入口。</param>
    public void Error(string? text, bool relogin = false)
    {
        ErrorText.Text = text;
        ErrorText.Visibility = string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
        ReLogin.Content = _owner == 0 ? "扫码登录" : "重新扫码登录";
        ReLogin.Visibility = relogin ? Visibility.Visible : Visibility.Collapsed;
        if (relogin)
        {
            LoadMore.Visibility = Visibility.Collapsed;
        }
    }

    private void ShowQuery(bool refresh = false)
    {
        StopLoading();
        Error(null);
        string term = Query.Text.Trim();
        bool guest = term.Length == 0 && _owner == 0;
        Guest.Visibility = guest ? Visibility.Visible : Visibility.Collapsed;
        NoResults.Visibility = Visibility.Collapsed;
        _listing = null;
        if (!guest)
        {
            if (term.Length == 0)
            {
                if (refresh)
                {
                    _following = new();
                }

                _listing = _following;
                _listing.Update(_settings, _current);
            }
            else if (RoomSearch.TryParseRoom(term, out long roomId))
            {
                ShowHint($"按 Enter 进入房间 {roomId}");
            }
            else if (term.Contains("://") || term.StartsWith("live.bilibili.com/", StringComparison.OrdinalIgnoreCase))
            {
                ShowHint("请输入有效的直播间链接");
            }
            else
            {
                _listing = new RoomListing(term);
            }
        }
        Matches.ItemsSource = _listing?.Items;
        Matches.Visibility = Summary.Visibility = _listing == null ? Visibility.Collapsed : Visibility.Visible;
        _scroll?.ScrollToTop();
        if (_listing is { NextPage: 1 } or { NeedsMoreLive: true })
        {
            LoadPage(delay: _listing.IsSearch && !refresh);
        }
        else
        {
            UpdateSummary();
        }
    }

    private async void LoadPage(bool delay = false)
    {
        if (_busy || _loading != null || _client is not { } client || _listing is not { HasMore: true } listing)
        {
            return;
        }

        Error(null);
        if (listing.RevealOffline(_settings, _current))
        {
            UpdateSummary();
            return;
        }
        using CancellationTokenSource loading = _loading = new CancellationTokenSource();
        CancellationToken ct = loading.Token;
        UpdateSummary();
        try
        {
            if (delay)
            {
                await Task.Delay(SearchDelay, ct);
            }

            while (true)
            {
                RoomPage page = listing.IsSearch
                    ? await client.SearchRoomsAsync(listing.Keyword, listing.NextPage, ct)
                    : await client.GetFollowingPageAsync(listing.NextPage, ct);
                if (ct.IsCancellationRequested)
                {
                    return;
                }

                if (!listing.IsSearch && listing.NextPage == 1)
                {
                    _lastRefresh = DateTime.UtcNow;
                }

                listing.Append(page, _settings, _current);
                if (!listing.NeedsMoreLive)
                {
                    break;
                }

                UpdateSummary();
                await Task.Delay(FollowingDelay, ct);
            }
        }
        catch (Exception e)
        {
            if (ct.IsCancellationRequested)
            {
                return;
            }

            if (_owner != 0 && Feedback.NeedsLogin(e))
            {
                SessionExpired?.Invoke();
            }
            else if (_owner == 0 && e is BilibiliException { Code: -352 })
            {
                Error("B 站限制了本次游客搜索，登录后可重试，也可以直接输入房间号。", true);
            }
            else
            {
                Error(Feedback.Describe(e), Feedback.NeedsLogin(e));
            }
        }
        finally
        {
            if (_loading == loading)
            {
                _loading = null;
                UpdateSummary();
            }
        }
    }

    private void ShowHint(string text)
    {
        NoResults.Text = text;
        NoResults.Visibility = Visibility.Visible;
    }

    private void UpdateSummary()
    {
        bool loading = _loading != null;
        bool background = loading && _listing is { NeedsMoreLive: true };
        bool more = !background
            && _listing is { HasMore: true, NextPage: > 1 }
            && ReLogin.Visibility != Visibility.Visible;
        LoadMore.Visibility = more ? Visibility.Visible : Visibility.Collapsed;
        LoadMore.IsEnabled = !loading && !_busy;
        Refresh.IsEnabled = (!loading || background) && !_busy;
        if (_listing == null)
        {
            return;
        }

        ObservableCollection<RoomItem> items = _listing.Items;
        CountLabel.Text = _listing.IsSearch ? $"全站搜索  ·  {items.Count} 个结果"
            : $"关注已加载 {items.Count}  ·  直播中 {_listing.LiveCount}";
        if (loading && !background)
        {
            CountLabel.Text += "  ·  加载中…";
        }

        if (!loading && items.Count == 0 && ErrorText.Visibility != Visibility.Visible)
        {
            ShowHint(_listing.IsSearch ? "未找到匹配的主播或直播间" : "暂无关注的直播间");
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
        if (_client != null)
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

        if (RoomSearch.TryParseRoom(Query.Text, out long id))
        {
            Selected?.Invoke(id);
        }
        else if (_listing is { IsSearch: true, Items.Count: > 0 })
        {
            Selected?.Invoke(_listing.Items[0].Room.RoomId);
        }
        else if (_listing is not { IsSearch: true })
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

        if (!_settings.Stars.Add(item.Room.RoomId))
        {
            _settings.Stars.Remove(item.Room.RoomId);
        }

        _listing?.Update(_settings, _current);
        FavoritesChanged?.Invoke();
    }

    private void LoginClick(object sender, RoutedEventArgs e) => RequestLogin?.Invoke();
    private void RefreshClick(object sender, RoutedEventArgs e) => ShowQuery(refresh: true);
    private void LoadMoreClick(object sender, RoutedEventArgs e) => LoadPage();
}
