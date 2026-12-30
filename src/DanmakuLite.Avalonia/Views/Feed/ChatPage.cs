using DanmakuLite.Desktop.Shell;
using DanmakuLite.Desktop.Views.Composer;
using DanmakuLite.Desktop.Views.Tools;
using DanmakuLite.Desktop.Views.Workspace;
using DanmakuLite.Services.Captions;
using DanmakuLite.Services.Rooms;
using DanmakuLite.Shell;
using DanmakuLite.Translation;
using DanmakuLite.Views.Captions;

namespace DanmakuLite.Desktop.Views.Feed;

internal sealed class ChatPage : UserControl, IRoomChat
{
    private readonly ClientContext _context;
    private readonly Window _owner;
    private readonly SpeechController _speech;
    private readonly DispatcherTimer _clock = new() { Interval = TimeSpan.FromMilliseconds(FeedController.IntervalMs) };
    private readonly RoomTools _tools;
    private readonly StatisticsStrip _statistics;
    private readonly CaptionStrip _captions;
    private readonly Panel _editor;
    private readonly TextBlock _problem = Ui.Text("");
    private readonly Button _clearUnread;
    private readonly Button _retry;
    private readonly Button _expand;
    private readonly ArrivalStrip _arrival;
    private readonly Border _status;
    private LiveMessage? _lastEntry;
    private bool _compact;
    private bool _strip;
    private bool _visible;
    private readonly TranslationCredit _credit = new()
    {
        Margin = new Thickness(0, 0, 9, 0),
        Padding = new Thickness(2, 0)
    };
    private bool _googleIncoming;

    internal ChatPage(Window owner, ClientContext context, DesktopActions desktop, SpeechController speech,
        Action toggleCaptions, Action<string> toast)
    {
        _context = context;
        _owner = owner;
        _speech = speech;
        Feed = new FeedController(context, desktop, toast);
        _tools = new RoomTools(context, desktop, speech, () =>
        {
            if (speech.Installing)
            {
                OpenCaptionSettings?.Invoke();
            }
            else
            {
                toggleCaptions();
            }
        });
        Workspace = new ChatWorkspace(owner, context.Settings, Feed, _tools, toast);
        _statistics = new StatisticsStrip(Workspace, _tools);
        _captions = new CaptionStrip(speech, Workspace, desktop);
        _captions.LayoutRequested += RefreshSpeech;
        _captions.HeightRequested += height =>
        {
            _context.Settings.CaptionHistoryHeight = height;
            RefreshSpeech();
            if (height > 0)
            {
                _context.Settings.CaptionHistoryHeight = _captions.HistoryHeight;
            }
            CaptionHeightChanged?.Invoke();
        };
        Composer = new ChatComposer(context, Feed.Model);
        _expand = Ui.Button("展开发送框", () => ExpandComposer?.Invoke(), "link");
        _expand.FontSize = 12;
        _expand.Height = _expand.MinHeight = 24;
        _expand.HorizontalAlignment = HorizontalAlignment.Center;
        _clearUnread = Ui.Button("仅看未读 · 退出筛选", () => ExitUnreadFilter?.Invoke(), "link");
        _clearUnread.MinHeight = 0;
        _clearUnread.Height = 24;
        _clearUnread.FontSize = 12;
        _retry = Ui.Button("重试", () => Retry?.Invoke(), "link");
        _problem.FontSize = 12;
        _problem.Bind(TextBlock.ForegroundProperty, _problem.GetResourceObservable("Gold"));
        _status = new Border
        {
            Child = Ui.Row("*,Auto", _problem, _retry),
            IsVisible = false,
            Padding = new Thickness(10, 1, 6, 1)
        };
        _status.Bind(Border.BackgroundProperty, _status.GetResourceObservable("GoldPanel"));
        _arrival = new ArrivalStrip(desktop, Feed.Model);
        Feed.EntranceChanged += ShowEntry;
        Workspace.Rebuilt += RefreshTools;
        _editor = new Panel { Children = { _expand, Composer } };
        DockPanel.SetDock(_arrival, Dock.Bottom);
        DockPanel messages = new() { Children = { _arrival, Workspace } };
        Content = Ui.Rows("Auto,Auto,Auto,Auto,Auto,Auto,*,Auto",
            _captions, _credit, Workspace.TabHost, _clearUnread, _statistics, _status, messages, _editor);
        SizeChanged += (_, e) =>
        {
            _statistics.Resize(e.NewSize.Height);
            if (_captions.IsVisible)
            {
                RefreshSpeech();
            }
        };
        _clock.Tick += (_, _) => Tick();
        Configure(false, false);
    }

    internal event Action? Retry;
    internal event Action? ExpandComposer;
    internal event Action? ExitUnreadFilter;
    internal event Action? OpenCaptionSettings;
    internal event Action<double>? CaptionMinimumChanged;
    internal event Action? CaptionHeightChanged;
    internal event Action<MiniCaptionLayout>? MiniLayoutChanged;
    internal MiniCaptionLayout MiniHistory { get; } = new();
    internal ChatWorkspace Workspace { get; }
    internal FeedController Feed { get; }
    internal ChatComposer Composer { get; }
    public string Draft => Feed.Model.Draft;
    public bool Sending => Feed.Model.Sending;

    public void Attach(long room, MessageTimeline timeline, long anchorId = 0)
    {
        _statistics.Reset();
        Composer.Attach(room, anchorId);
        _tools.Attach(room, anchorId);
        Feed.Attach(timeline, anchorId);
        Composer.SetLoggedIn(_context.Accounts.Current != null);
        _status.IsVisible = false;
    }

    public void Status(bool live, bool loggedIn, string? problem = null, bool retry = true)
    {
        Composer.SetLoggedIn(loggedIn);
        Feed.SetLive(live);
        _problem.Text = problem;
        ToolTip.SetTip(_problem, problem);
        _retry.IsVisible = retry;
        _status.IsVisible = !string.IsNullOrEmpty(problem) && !_strip;
        if (_captions.Expanded)
        {
            RefreshSpeech();
        }
    }

    internal void Configure(bool compact, bool strip)
    {
        _compact = compact;
        _strip = strip;
        Feed.Configure(compact);
        Workspace.Configure(compact || strip);
        Workspace.IsVisible = !strip;
        _clearUnread.IsVisible = compact && !strip && Feed.OnlyUnread;
        Composer.IsVisible = _context.Settings.ShowComposer || strip;
        Composer.ApplyOptions(_context.Settings.Composer);
        Composer.Configure(compact, strip);
        _expand.IsVisible = !Composer.IsVisible;
        _status.IsVisible = !string.IsNullOrEmpty(_problem.Text) && !strip;
        RefreshTools();
        ShowEntry(_lastEntry);
        SetVisible(_visible);
    }

    internal void SetVisible(bool visible)
    {
        _visible = visible;
        bool active = visible && !_strip;
        _clock.IsEnabled = active;
        Workspace.Show(active);
        if (active)
        {
            Tick();
        }
        else
        {
            Composer.HideOverlays();
        }
    }

    private void Tick()
    {
        Feed.Tick();
        if (!_strip)
        {
            _statistics.Update(Feed);
        }
    }

    private void RefreshTools()
    {
        _statistics.Invalidate();
        _statistics.IsVisible = false;
        if (_visible && !_strip)
        {
            _statistics.Update(Feed);
        }
        RefreshSpeech();
    }

    internal void ApplyTranslation(TranslationProfile profile)
    {
        _googleIncoming = profile.Incoming.Mode == TranslationMode.Google;
        _tools.CaptionMode = profile.Captions.Mode;
        _captions.Route = profile.Captions;
        RefreshSpeech();
    }

    internal bool CollapseCaptionHistory()
    {
        if (!_captions.Expanded)
        {
            return false;
        }
        _captions.ToggleHistory();
        return true;
    }

    internal void RefreshSpeech()
    {
        bool separate = !_strip && (Workspace.Tools & FeedGroup.Captions) != 0;
        var subscriptions = Feed.Subscriptions;
        bool entrance = subscriptions.UsesPreview(LiveEventKind.Enter)
            || subscriptions.UsesPreview(LiveEventKind.EntryEffect)
            || subscriptions.UsesPreview(LiveEventKind.GuardEntry);
        double extra = (subscriptions.HasStatistics ? 26 : 0) + (entrance ? 30 : 0);
        CaptionLayout layout = new(_strip, _compact, !separate && _speech.Listening,
            !separate && _speech.StreamError, extra);
        double preference = _context.Settings.MiniCaptionHistoryHeight;
        double miniHeight = MiniHistory.Expanded ? MiniHistory.HistoryHeight : preference;
        _captions.Update(layout, _owner.ClientSize, _googleIncoming, _status.IsVisible,
            _strip ? miniHeight : _context.Settings.CaptionHistoryHeight);
        _credit.Show(!_strip && _googleIncoming || _captions.GoogleCredit);
        // 迷你模式的单行字幕和翻译标识共享输入区留白，避免输入框随翻译结果跳动。
        _editor.Margin = _strip && _credit.IsVisible && !_captions.Expanded ? new Thickness(0, -6, 0, -6) : default;
        double fixedHeight = _strip && _captions.Expanded ? layout.ExpandedBase(_credit.IsVisible) : 0;
        if (MiniHistory.Configure(fixedHeight, preference))
        {
            MiniLayoutChanged?.Invoke(MiniHistory);
        }
        CaptionMinimumChanged?.Invoke(!_strip && layout.Visible ? layout.MinimumHeight(_captions.Expanded) : 0);
    }

    private void ShowEntry(LiveMessage? entry)
    {
        _lastEntry = entry;
        _arrival.Show(entry, Feed, _compact, _strip);
    }

    internal void ResetRankings() => _tools.Reset();
    public void BindComposer(ComposerSession? session) => Composer.BindSession(session);

    public void BeginSend(bool emoticon) => Composer.BeginSend(emoticon);
    public void EndSend(bool success) => Composer.EndSend(success);
    public void Compose() => Composer.Compose();

    internal void Close()
    {
        _clock.Stop();
        Composer.HideOverlays();
        Workspace.Close();
    }
}
