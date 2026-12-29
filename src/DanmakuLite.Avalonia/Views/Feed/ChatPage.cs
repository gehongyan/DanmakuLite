using DanmakuLite.Desktop.Shell;
using DanmakuLite.Desktop.Views.Composer;
using DanmakuLite.Desktop.Views.Tools;
using DanmakuLite.Desktop.Views.Workspace;
using DanmakuLite.Services.Captions;
using DanmakuLite.Shell;
using DanmakuLite.Translation;

namespace DanmakuLite.Desktop.Views.Feed;

internal sealed class ChatPage : UserControl, IRoomChat
{
    private readonly ClientContext _context;
    private readonly DesktopActions _desktop;
    private readonly DispatcherTimer _clock = new() { Interval = TimeSpan.FromMilliseconds(80) };
    private readonly RoomTools _tools;
    private readonly StatisticsStrip _statistics;
    private readonly CaptionStrip _captions;
    private readonly TextBlock _problem = Ui.Text("", null, true);
    private readonly Button _retry;
    private readonly Button _expand;
    private readonly TextBlock _arrival = Ui.Text("", "mint");
    private readonly Grid _status;
    private LiveMessage? _lastEntry;
    private bool _compact;
    private bool _strip;
    private bool _visible;
    private readonly TranslationCredit _credit = new() { Margin = new Thickness(6, 2) };
    private bool _googleIncoming;
    private bool _googleCaptions;

    internal ChatPage(Window owner, ClientContext context, DesktopActions desktop, SpeechController speech,
        Action toggleCaptions, Action<string> toast)
    {
        _context = context;
        _desktop = desktop;
        Feed = new FeedController(context, desktop, toast);
        _tools = new RoomTools(context, desktop, speech, toggleCaptions);
        Workspace = new ChatWorkspace(owner, context.Settings, Feed, _tools, toast);
        _statistics = new StatisticsStrip(Workspace, _tools);
        _captions = new CaptionStrip(speech, Workspace, toggleCaptions, desktop);
        Composer = new ChatComposer(context, Feed.Model);
        _expand = Ui.Button("展开发送框", () => ExpandComposer?.Invoke(), "link");
        _expand.FontSize = 12;
        _expand.Height = _expand.MinHeight = 24;
        _expand.HorizontalAlignment = HorizontalAlignment.Center;
        _retry = Ui.Button("重新连接", () => Retry?.Invoke(), "link");
        _problem.MaxLines = 2;
        _status = Ui.Row("*,Auto", _problem, _retry);
        _status.IsVisible = false;
        _status.Margin = new Thickness(10, 3, 6, 3);
        _arrival.Margin = new Thickness(12, 3);
        _arrival.IsVisible = false;
        Ui.AttachMenu(_arrival, () => _lastEntry == null ? [] :
            _desktop.MessageMenu(_lastEntry, Feed.Model.ShowNickname));
        Feed.EntranceChanged += ShowEntry;
        Workspace.Rebuilt += RefreshTools;
        Panel editor = new() { Children = { _expand, Composer } };
        Content = Ui.Rows("Auto,Auto,*,Auto,Auto,Auto,Auto",
            _status, _statistics, Workspace, _arrival, _captions, _credit, editor);
        _clock.Tick += (_, _) => Tick();
        Configure(false, false);
    }

    internal event Action? Retry;
    internal event Action? ExpandComposer;
    internal ChatWorkspace Workspace { get; }
    internal FeedController Feed { get; }
    internal ChatComposer Composer { get; }
    public string Draft => Feed.Model.Draft;
    public bool Sending => Feed.Model.Sending;

    public void Attach(long room, MessageTimeline timeline, long anchorId = 0)
    {
        _statistics.Invalidate();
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
        _retry.IsVisible = retry;
        _status.IsVisible = !string.IsNullOrEmpty(problem) && !_strip;
    }

    internal void Configure(bool compact, bool strip)
    {
        _compact = compact;
        _strip = strip;
        Feed.Configure(compact);
        Workspace.Configure(compact || strip);
        Workspace.IsVisible = !strip;
        Composer.IsVisible = _context.Settings.ShowComposer || strip;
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
        if (!_compact)
        {
            _statistics.Update(Feed);
        }
    }

    private void RefreshTools()
    {
        _statistics.Invalidate();
        _statistics.IsVisible = false;
        if (_visible && !_compact && !_strip)
        {
            _statistics.Update(Feed);
        }
        RefreshSpeech();
    }

    internal void ApplyTranslation(TranslationProfile profile)
    {
        _googleIncoming = profile.Incoming.Mode == TranslationMode.Google;
        _tools.GoogleCaptions = _googleCaptions = profile.Captions.Mode == TranslationMode.Google;
        _captions.ShowOriginal = profile.Captions.ShowOriginal;
        RefreshSpeech();
    }

    internal void RefreshSpeech()
    {
        _captions.Update(Feed.Model.TextSize, _strip, _compact);
        _credit.Show(!_strip && _googleIncoming || _googleCaptions && _captions.IsVisible);
    }

    private void ShowEntry(LiveMessage? entry)
    {
        _lastEntry = entry;
        _arrival.IsVisible = entry != null && !_strip;
        if (entry == null)
        {
            _arrival.Text = "";
            return;
        }
        string name = Feed.Model.ShowNickname && entry.Nickname.Length > 0 ? entry.Nickname : "有观众";
        string action = entry.Event == LiveEventKind.GuardEntry ? "大航海进场" : "进入了直播间";
        _arrival.Text = $"{name}  {action}";
        _arrival.FontSize = Math.Max(12, Feed.Model.TextSize - 1);
    }

    internal void ResetRankings() => _tools.Reset();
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
