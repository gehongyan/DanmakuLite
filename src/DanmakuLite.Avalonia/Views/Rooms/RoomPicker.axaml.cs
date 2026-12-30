using Avalonia.Controls.Templates;
using Avalonia.VisualTree;
using DanmakuLite.Desktop.Shell;
using DanmakuLite.Shell;
using DanmakuLite.ViewModels.Rooms;

namespace DanmakuLite.Desktop.Views.Rooms;

internal sealed partial class RoomPicker : UserControl, IRoomPicker
{
    private readonly RoomBrowser _browser = new();
    private readonly ClientContext _context;
    private bool _active;
    private bool _busy;

    internal event Action? UpdateRequested;

    internal void ShowUpdate(Version? version, bool busy)
    {
        UpdateNotice.IsVisible = version != null;
        UpdateNotice.IsEnabled = !busy;
        UpdateNotice.Content = $"发现新版本 · 更新至 {version}";
    }

    internal RoomPicker(ClientContext context)
    {
        _context = context;
        InitializeComponent();
        UpdateNotice.Click += (_, _) => UpdateRequested?.Invoke();
        _browser.Changed += RefreshResults;
        _browser.Failed += Error;
        _browser.SessionExpired += () => SessionExpired?.Invoke();
        Rooms.ItemTemplate = new FuncDataTemplate<RoomItem>((_, _) =>
            new RoomCard(context, Choose, ToggleStar), supportsRecycling: true);
        Rooms.AddHandler(ScrollViewer.ScrollChangedEvent, Scrolled);
        Search.PropertyChanged += (_, e) =>
        {
            if (e.Property == TextBox.TextProperty)
            {
                ClearQuery.IsVisible = !string.IsNullOrEmpty(Search.Text);
                if (_active)
                {
                    Find();
                }
            }
        };
        Search.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                e.Handled = true;
                Enter();
            }
        };
        Go.Click += (_, _) => Enter();
        ClearQuery.Click += (_, _) =>
        {
            Search.Clear();
            Search.Focus();
        };
        Refresh.Click += (_, _) => Find(true);
        Login.Click += (_, _) => LoginRequested?.Invoke();
        ReLogin.Click += (_, _) => LoginRequested?.Invoke();
        More.Click += (_, _) => LoadMore();
    }

    internal event Action<long>? Selected;
    internal event Action? LoginRequested;
    internal event Action? SessionExpired;
    internal event Action? FavoritesChanged;

    internal void Open(long current, bool keep = false)
    {
        _active = false;
        if (!keep)
        {
            Search.Clear();
        }
        _browser.Open(_context.Directory, _context.Settings, _context.Accounts.Current, current);
        _active = true;
        SetBusy(false);
        Find();
        Search.Focus();
    }

    internal void Leave()
    {
        _active = false;
        _browser.StopLoading();
    }

    internal void Reset()
    {
        Leave();
        _browser.Reset();
        Rooms.ItemsSource = null;
        Search.Clear();
    }

    public void SetBusy(bool busy)
    {
        _busy = busy;
        if (busy)
        {
            _browser.StopLoading();
        }

        Search.IsEnabled = ClearQuery.IsEnabled = Go.IsEnabled = Rooms.IsEnabled = !busy;
        Error(busy ? "正在确认直播间…" : null);
        RefreshResults();
    }

    public void Error(string? text, bool relogin = false)
    {
        Notice.IsVisible = !string.IsNullOrEmpty(text);
        Problem.Text = text;
        ReLogin.IsVisible = relogin;
        ReLogin.Content = _browser.SignedIn ? "重新扫码登录" : "扫码登录";
        More.IsVisible = _browser.HasMore && !relogin;
        if (Notice.IsVisible)
        {
            Hint.IsVisible = false;
        }
    }

    private void Find(bool refresh = false)
    {
        Error(null);
        _browser.Find(Search.Text ?? "", refresh);
        Rooms.GetVisualDescendants().OfType<ScrollViewer>().FirstOrDefault()?.ScrollToHome();
    }

    private void RefreshResults()
    {
        RoomListing? listing = _browser.Listing;
        Guest.IsVisible = _browser.Guest;
        GuestTitle.Text = _context.Accounts.Restoring ? "正在恢复登录状态…" : "登录后查看正在直播的关注";
        Login.IsEnabled = !_context.Accounts.Restoring;
        if (!ReferenceEquals(Rooms.ItemsSource, listing?.Items))
        {
            Rooms.ItemsSource = listing?.Items;
        }
        Rooms.IsVisible = Summary.IsVisible = listing != null;
        bool background = _browser.Loading && listing is { NeedsMoreLive: true };
        Refresh.IsEnabled = !_busy && (!_browser.Loading || background);
        More.IsVisible = _browser.HasMore && !ReLogin.IsVisible;
        More.IsEnabled = !_busy && !_browser.Loading;
        string? hint = _browser.Hint;
        if (listing != null)
        {
            Count.Text = listing.IsSearch ? $"全站搜索  ·  {listing.Items.Count} 个结果"
                : $"关注已加载 {listing.Items.Count}  ·  直播中 {listing.LiveCount}";
            if (_browser.Loading && !background)
            {
                Count.Text += "  ·  加载中…";
            }
            else if (listing.Items.Count == 0)
            {
                hint = listing.IsSearch ? "未找到匹配的主播或直播间" : "暂无关注的直播间";
            }
        }
        Hint.Text = hint;
        Hint.IsVisible = hint != null && !Notice.IsVisible;
    }

    private void Enter()
    {
        if (_browser.Resolve(Search.Text ?? "") is long roomId)
        {
            Choose(roomId);
        }
        else if (_browser.Listing is not { IsSearch: true })
        {
            Error("请输入有效的房间号、直播间链接或关键词");
        }
    }

    private void Choose(long roomId)
    {
        if (!_busy && _active)
        {
            Selected?.Invoke(roomId);
        }
    }

    private void ToggleStar(long id)
    {
        _browser.ToggleFavorite(id);
        FavoritesChanged?.Invoke();
    }

    private void Scrolled(object? sender, ScrollChangedEventArgs e)
    {
        if (More.IsVisible && e.OffsetDelta.Y > 0 && e.ExtentDelta.Y == 0 && e.ViewportDelta.Y == 0
            && e.Source is ScrollViewer scroll && scroll.Extent.Height - scroll.Viewport.Height - scroll.Offset.Y < 80)
        {
            LoadMore();
        }
    }

    private void LoadMore()
    {
        if (_active && !_busy && !_browser.Loading)
        {
            Error(null);
            _ = _browser.LoadPageAsync();
        }
    }
}
