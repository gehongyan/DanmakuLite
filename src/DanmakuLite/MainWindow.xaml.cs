using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using DanmakuLite.Effects;
using DanmakuLite.Interop;
using DanmakuLite.Models;
using DanmakuLite.Speech;
using DanmakuLite.Themes;
using DanmakuLite.Translation;
using DanmakuLite.Updates;
using DanmakuLite.Views;

namespace DanmakuLite;

public partial class MainWindow : Window
{
    private readonly LocalStore _store = new();
    private readonly AppSettings _settings;
    private readonly BilibiliClient _client = new();
    private readonly PresenceMonitor _presence;
    private readonly SpeechController _speech;
    private SpeechModel _model;
    private TranslationProfile _translation;
    private readonly HttpClient _localTranslation = TranslationClient(useProxy: false);
    private readonly HttpClient _onlineTranslation = TranslationClient(useProxy: true);
    private readonly UpdateClient _updates = new();
    private readonly DispatcherTimer _updateTimer = new() { Interval = TimeSpan.FromHours(6) };
    private UpdateRelease? _available;
    private bool _updating;
    private readonly BackdropMonitor _backdrop;
    private readonly DispatcherTimer _noticeTimer = new() { Interval = TimeSpan.FromSeconds(3) };
    private readonly DispatcherTimer _saveTimer = new() { Interval = TimeSpan.FromMilliseconds(550) };
    private readonly DispatcherTimer _hoverTimer = new() { Interval = TimeSpan.FromMilliseconds(100) };
    private readonly CancellationTokenSource _lifetime = new();
    private DesktopIntegration? _desktop;
    private Account? _account;
    private RoomSession? _session;
    private CancellationTokenSource? _connection;
    private CancellationTokenSource? _selecting;
    private CancellationTokenSource? _restoring;
    private CancellationTokenSource? _preparingFfmpeg;
    private string? _decoderPath;
    private Screen _page;
    private Screen _loginFrom;
    private bool _compact;
    private bool _inputOnly;
    private bool _settingsFromStrip;
    private bool _loginFromStrip;
    private bool _hotKeyActive;
    private bool _arranging;
    private bool _exiting;
    private int _captionWheelDelta;
    private bool _captionsExpanded;

    public MainWindow()
    {
        _settings = _store.ReadSettings();
        _backdrop = new BackdropMonitor(this);
        _backdrop.Changed += ApplyAppearance;
        _translation = _store.ReadTranslation();
        _model = new SpeechModel(_settings.SpeechLanguage);
        _speech = new SpeechController(() => _model.IsInstalled,
            (progress, ct) => Task.Run(() => _model.InstallAsync(progress, ct), ct),
            (room, report, ct) => _client.StreamVoiceAsync(room,
                (pcm, token) => _model.RecognizeAsync(pcm, report, token), ct, _decoderPath));
        InitializeComponent();
        _presence = new PresenceMonitor(_client.MaintainPresenceAsync, Settings.ShowPresence);
        long? CurrentRoom() => _page == Screen.Chat && !_exiting ? _session?.Room.RoomId : null;
        var roomMenu = new RoomMenu(CurrentRoom, OpenUrl, CopyRoomInfo);
        RoomButton.ContextMenu = roomMenu;
        AvatarButton.Click += (_, _) => roomMenu.OpenRoom();
        StripHandle.ContextMenu = new RoomMenu(CurrentRoom, OpenUrl, CopyRoomInfo, () => Navigate(Screen.Chat));
        IsVisibleChanged += (_, _) => { UpdateSampling(); UpdateHoverFrame(); };
        MouseEnter += (_, _) => UpdateHoverFrame();
        MouseLeave += (_, _) => UpdateHoverFrame();
        _hoverTimer.Tick += (_, _) => UpdateHoverFrame();
        if (_settings.Left is { } left && _settings.Top is { } top)
        {
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = left;
            Top = top;
        }

        _noticeTimer.Tick += (_, _) => Dismiss();
        _saveTimer.Tick += (_, _) => Save();
        Rooms.Selected += SelectRoom;
        Rooms.RequestLogin += OpenLogin;
        Rooms.SessionExpired += SessionExpired;
        Rooms.FavoritesChanged += ScheduleSave;
        Rooms.UpdateRequested += () =>
        {
            if (_updating || _available == null) return;
            Navigate(Screen.Settings);
            RunUpdate(manual: true);
        };
        Chat.SendRequested += SendMessage;
        Chat.RetryRequested += Reconnect;
        Chat.LoginRequested += OpenLogin;
        Chat.IncomingTranslationFailed += Toast;
        Chat.EmojiPanel.LoadItems = _client.GetEmoticonsAsync;
        Chat.EmojiPanel.SessionExpired += SessionExpired;
        Login.Confirmed += SignedIn;
        Settings.AccountRequested += AccountAction;
        Settings.Changed += ApplySettings;
        _speech.Changed += UpdateSpeech;
        CaptionRows.ReviewChanged += CaptionReviewChanged;
        Settings.SpeechRequested += SpeechRequested;
        Settings.FfmpegRequested += async () => await PrepareFfmpegAsync(startCaptions: false);
        Settings.TranslationRequested += OpenTranslation;
        Settings.ManualModelRequested += ShowModelHelp;
        Settings.LanguageChanged += language =>
        {
            _model = new SpeechModel(language);
            _speech.RefreshModel();
        };
        Deactivated += (_, _) => Settings.CancelRecording();
        Settings.RegisterKey += key =>
        {
            if (_desktop?.TrySetHotKey(key) != true) return false;
            _hotKeyActive = true;
            return true;
        };
        Settings.ResetRequested += ResetBounds;
        Settings.ExitRequested += Exit;
        Settings.RepositoryRequested += OpenUrl;
        Settings.LicensesRequested += () => new LicensesWindow { Owner = this }.ShowDialog();
        Settings.UpdateRequested += () => RunUpdate(manual: true);
        _updateTimer.Tick += (_, _) => RunUpdate(manual: false);
        ApplySettings();
        ConfigureTranslation();
    }

    private async void WindowLoaded(object sender, RoutedEventArgs e)
    {
        if (_desktop != null) return;
        _desktop = new DesktopIntegration(this, ToggleFromDesktop, RestoreWindow,
            () => { RestoreWindow(); Navigate(Screen.Rooms); },
            () => { RestoreWindow(); Navigate(Screen.Settings); }, Exit);
        _desktop.SystemSettingsChanged += RefreshSystemTheme;
        _desktop.ResizeEdgeHovered += UpdateHoverFrame;
        UpdateHoverFrame();
        _hotKeyActive = _desktop.TrySetHotKey(_settings.HotKey);
        if (_settings.Version == 0) ScheduleSave();
        Navigate(Screen.Rooms);
        if (!_hotKeyActive) Toast("老板键不可用，请在设置中重新录制");
        _updateTimer.Start();
        RunUpdate(manual: false);
        await RestoreSessionAsync();
    }

    private async Task RestoreSessionAsync()
    {
        using var restore = _restoring = new CancellationTokenSource();
        string? failure = null;
        try
        {
            var stored = _store.ReadSession();
            if (string.IsNullOrEmpty(stored)) return;
            _client.ImportSession(stored);
            if (_page == Screen.Rooms) Rooms.Open(_client, _settings, null, 0, true);
            var account = await _client.GetAccountAsync(restore.Token);
            if (restore.IsCancellationRequested) return;
            _account = account;
            if (account == null)
            {
                _client.ClearSession();
                _store.ClearSession();
                failure = "登录已过期，请重新扫码";
                return;
            }
            _settings.SwitchAccount(account.UserId);
            UpdatePresence();
        }
        catch (Exception ex)
        {
            if (restore.IsCancellationRequested) return;
            _client.ClearSession();
            failure = ex is CryptographicException or InvalidDataException or IOException
                ? "无法读取保存的登录状态，请重新扫码" : Feedback.Describe(ex);
        }
        finally
        {
            if (restore == _restoring)
            {
                _restoring = null;
                if (!_exiting)
                {
                    if (_page == Screen.Rooms && _selecting == null)
                        Rooms.Open(_client, _settings, _account, 0, false, keepQuery: true);
                    if (_page == Screen.Settings) Settings.Open(_settings, _account, _hotKeyActive);
                    if (failure != null) Toast(failure);
                }
            }
        }
    }

    private void SignedIn(Account account, string session)
    {
        _restoring?.Cancel();
        _restoring = null;
        _client.ImportSession(session);
        Chat.ClosePicker();
        if (_settings.Owner != 0 && _settings.Owner != account.UserId) ForgetRoom();
        _account = account;
        _settings.SwitchAccount(account.UserId);
        Rooms.Reset();
        if (_session != null) Connect(_session);
        Navigate(_loginFrom == Screen.Chat && _session != null ? Screen.Chat : Screen.Rooms, _loginFromStrip);
        ScheduleSave();
        try
        {
            _store.SaveSession(session);
            Toast("登录成功");
        }
        catch (Exception ex) when (ex is CryptographicException or IOException or UnauthorizedAccessException)
        {
            Toast("已登录，未能保存登录状态");
        }
    }

    private void SessionExpired()
    {
        _speech.Stop();
        if (_account == null) return;
        _account = null;
        StopConnection();
        UpdatePresence();
        _client.ClearSession();
        Rooms.Reset();
        try { _store.ClearSession(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Toast("旧登录文件清理失败，请检查目录权限");
        }
        const string hint = "登录已失效，请重新扫码";
        if (_session != null)
        {
            StateLabel.Text = "未连接";
            SetLiveColor(false);
            Chat.Status(_session.Room.IsLive, false, hint);
        }
        if (_page == Screen.Rooms)
        {
            Rooms.Open(_client, _settings, null, _session?.Room.RoomId ?? 0, false);
            Rooms.Error(hint);
        }
        else if (_page == Screen.Settings) Settings.Open(_settings, null, _hotKeyActive);
    }

    private void AccountAction()
    {
        if (Chat.Sending) { Toast("请等待本次发送完成"); return; }
        if (_account == null) { OpenLogin(); return; }
        ForgetRoom();
        _client.ClearSession();
        _account = null;
        _settings.SwitchAccount(0);
        Rooms.Reset();
        Save();
        Navigate(Screen.Rooms);
        try { _store.ClearSession(); Toast("已退出登录"); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Rooms.Error("未能删除本地登录文件，请检查目录权限");
        }
    }

    private async void SelectRoom(long id)
    {
        if (_selecting != null) return;
        if (_restoring != null) { Rooms.Error("正在恢复登录状态，请稍候再试"); return; }
        using var selecting = _selecting = new CancellationTokenSource();
        Rooms.SetBusy(true);
        try
        {
            var room = await _client.GetRoomAsync(id, selecting.Token);
            if (selecting.IsCancellationRequested) return;
            if (_session != null && Chat.Sending) { Rooms.SetBusy(false); Rooms.Error("请等待本次发送结束后再切换"); return; }
            var history = _session?.Room.RoomId == room.RoomId && _session.Room.UserId == room.UserId
                ? _session.Timeline : null;
            if (history == null) _speech.Stop();
            StopConnection();
            _session = new RoomSession(_client, room, history);
            if (history == null) Chat.Attach(room.RoomId, _session.Timeline, room.UserId);
            _settings.Visit(room.RoomId);
            Rooms.SetBusy(false);
            Navigate(Screen.Chat);
            Connect(_session);
            ScheduleSave();
        }
        catch (Exception ex)
        {
            if (selecting.IsCancellationRequested) return;
            Rooms.SetBusy(false);
            if (Feedback.NeedsLogin(ex)) SessionExpired();
            Rooms.Error(Feedback.Describe(ex), Feedback.NeedsLogin(ex));
        }
        finally
        {
            if (_selecting == selecting) _selecting = null;
        }
    }

    private void ForgetRoom()
    {
        _speech.Stop();
        StopConnection();
        _session = null;
        UpdatePresence();
        Chat.Attach(0, new MessageTimeline());
        Avatar.Url = null;
        Avatar.NameText = null;
        RoomName.Text = "";
    }

    private void Reconnect()
    {
        if (_session == null) return;
        if (_account == null) OpenLogin();
        else Connect(_session);
    }

    private void StopConnection()
    {
        _presence.Stop();
        _connection?.Cancel();
        _session?.Timeline.ClearStatistics();
    }

    private async void Connect(RoomSession session)
    {
        StopConnection();
        using var connection = _connection = new CancellationTokenSource();
        void UpdateState(string label, string? detail, bool retry)
        {
            if (connection.IsCancellationRequested || session != _session || _exiting) return;
            var room = session.Room;
            Avatar.Url = room.Avatar;
            Avatar.NameText = RoomName.Text = room.Name;
            RoomButton.ToolTip = $"{room.Name} · {room.RoomId} · 点击切换直播间，右键查看更多操作";
            Number.Text = room.RoomId.ToString();
            StateLabel.Text = label;
            SetLiveColor(session.IsConnected);
            UpdatePresence();
            Chat.Status(room.IsLive, _account != null, detail, retry);
            if (!room.IsLive && _speech.Listening) _speech.Stop();
            UpdateSpeech();
        }
        try
        {
            await session.RunAsync(UpdateState, connection.Token);
        }
        catch (Exception error)
        {
            if (connection.IsCancellationRequested || session != _session) return;
            if (Feedback.NeedsLogin(error) && _account != null) SessionExpired();
            else UpdateState("未连接", Feedback.Describe(error), true);
        }
        finally
        {
            if (_connection == connection)
            {
                _connection = null;
                UpdatePresence();
            }
        }
    }

    private void UpdatePresence()
    {
        var roomId = _connection is { IsCancellationRequested: false } && _session is { IsConnected: true, Room.IsLive: true }
            ? _session.Room.RoomId : 0;
        _presence.Update(_settings.MaintainPresence && !_exiting, _account?.UserId ?? 0, roomId);
    }

    private void SetLiveColor(bool live)
    {
        var key = live ? "Mint" : "Muted";
        Light.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, key);
        StateLabel.SetResourceReference(TextBlock.ForegroundProperty, key);
    }

    private async void CaptionClick(object sender, RoutedEventArgs e)
    {
        if (_preparingFfmpeg != null) { _preparingFfmpeg.Cancel(); return; }
        if (_session == null || !_speech.Installed)
        {
            Navigate(Screen.Settings);
            Settings.SpeechAction.BringIntoView();
            Settings.SpeechAction.Focus();
            return;
        }
        if (_speech.Listening) { _speech.Stop(); return; }
        if (_session?.Room.IsLive != true) { Toast("开播后可开启字幕"); return; }
        await PrepareFfmpegAsync(startCaptions: true);
    }

    private bool ConfirmFfmpeg(FfmpegSource source, string? failure)
    {
        if (source == FfmpegSource.Portable && PortableFfmpeg.InstallDirectory == null)
            throw new InvalidOperationException("没有可用的本机安装目录，请手动选择 ffmpeg.exe。");
        string description = source switch
        {
            FfmpegSource.WinGet => "使用 WinGet 从 winget 源为当前用户安装 Gyan.FFmpeg.Essentials？\n\n由 WinGet 管理安装目录和命令链接，不升级已有版本。",
            FfmpegSource.Chocolatey => "使用 Chocolatey 从社区源安装 ffmpeg？\n\n确认后将接受软件包许可并运行社区安装脚本，由 Chocolatey 管理安装位置。浮幕不会主动请求管理员权限。",
            _ => $"从 GitHub 上的 GyanD/codexffmpeg 下载 FFmpeg {PortableFfmpeg.Version} Essentials？\n\n约 114 MiB。校验 SHA-256 后仅提取 ffmpeg.exe，不修改 PATH。\n\n安装目录\n{PortableFfmpeg.InstallDirectory}"
        };
        return MessageBox.Show(this, (failure ?? "字幕需要 FFmpeg，本机尚未检测到。") + "\n\n" + description,
            "安装 FFmpeg", MessageBoxButton.OKCancel, MessageBoxImage.Question, MessageBoxResult.Cancel) == MessageBoxResult.OK;
    }

    private async Task PrepareFfmpegAsync(bool startCaptions)
    {
        if (_preparingFfmpeg != null) { _preparingFfmpeg.Cancel(); return; }
        if (_speech.Listening || _speech.Installing || _exiting) return;
        var session = _session;
        var page = _page;
        var model = _model;
        var preferred = _settings.FfmpegPath;
        bool Current() => !_exiting && IsVisible && _page == page && !_speech.Installing && !_speech.Listening &&
            preferred == _settings.FfmpegPath &&
            (!startCaptions || session == _session && session?.Room.IsLive == true && _model == model && _speech.Installed);
        using var pending = _preparingFfmpeg = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        Settings.ShowFfmpegProgress("正在检查 FFmpeg…");
        UpdateSpeech();
        bool installing = false;
        void Started(FfmpegSource source)
        {
            installing = true;
            string status = source == FfmpegSource.Portable ? "正在下载并校验 FFmpeg…" : $"正在通过 {source} 安装 FFmpeg…";
            Settings.ShowFfmpegProgress(status);
            UpdateSpeech();
            if (page == Screen.Chat) Toast(status + " 再点字幕可取消");
        }
        try
        {
            _decoderPath = await new FfmpegSetup().EnsureAsync(preferred,
                (source, error) => Current() && ConfirmFfmpeg(source, error) && Current(), Started, pending.Token);
        }
        catch (OperationCanceledException) when (pending.IsCancellationRequested) { return; }
        catch (InvalidOperationException error)
        {
            if (Current())
            {
                if (_page != Screen.Settings) Navigate(Screen.Settings);
                Settings.ChooseFfmpeg.BringIntoView();
                Toast(error.Message);
            }
            return;
        }
        finally
        {
            _preparingFfmpeg = null;
            if (!_exiting)
            {
                Settings.ShowFfmpegProgress(null);
                UpdateSpeech();
                if (pending.IsCancellationRequested) Toast("已取消安装 FFmpeg");
            }
        }
        if (_decoderPath == null || !Current() || pending.IsCancellationRequested) return;
        if (installing) Dismiss();
        if (!startCaptions) { Toast("FFmpeg 已就绪"); return; }
        if (page == Screen.Settings) Navigate(Screen.Chat, _settingsFromStrip);
        await _speech.ListenAsync(session!.Room.RoomId);
    }

    private static HttpClient TranslationClient(bool useProxy) => new(new SocketsHttpHandler
    {
        UseProxy = useProxy, AllowAutoRedirect = false, UseCookies = false,
        PooledConnectionLifetime = TimeSpan.FromMinutes(10)
    }) { Timeout = Timeout.InfiniteTimeSpan };

    private CaptionTranslator TranslatorFor(TranslationOptions options)
    {
        bool local = options.Mode == TranslationMode.Ollama || options.Mode == TranslationMode.OpenAI &&
            Uri.TryCreate(options.Endpoint, UriKind.Absolute, out var endpoint) && endpoint.IsLoopback;
        return new CaptionTranslator(local ? _localTranslation : _onlineTranslation);
    }

    private void OpenTranslation(TranslationArea area)
    {
        var dialog = new TranslationWindow(_translation, area, TranslatorFor) { Owner = this };
        if (dialog.ShowDialog() != true || _exiting) return;
        try
        {
            var previous = _translation;
            var next = previous.Change(area, dialog.Result, dialog.NewApiKey, dialog.NewBaiduSecret, dialog.NewGoogleKey);
            var affected = Enum.GetValues<TranslationArea>().Where(other => area != other && !previous.SameService(next, other))
                .Select(other => other switch
                {
                    TranslationArea.Captions => "主播字幕",
                    TranslationArea.Draft => "待发弹幕",
                    _ => "收到的弹幕"
                }).ToArray();
            if (affected.Length != 0 && MessageBox.Show(this,
                $"「{string.Join("、", affected)}」也在使用此服务。保存会同步修改这些区域的服务设置，清除必需的密钥会关闭相应翻译。\n\n确认保存？",
                "更新共用翻译服务", MessageBoxButton.OKCancel, MessageBoxImage.Question, MessageBoxResult.Cancel)
                != MessageBoxResult.OK) return;
            _store.SaveTranslation(next);
            _translation = next;
            ConfigureTranslation(previous);
        }
        catch (InvalidOperationException error) { Toast(error.Message); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or CryptographicException)
        {
            Toast("无法加密保存翻译设置，请检查用户目录权限");
        }
    }

    private void ConfigureTranslation(TranslationProfile? previous = null)
    {
        foreach (var area in Enum.GetValues<TranslationArea>())
        {
            var options = _translation.For(area);
            Settings.ShowTranslation(area, options);
            if (previous != null && previous.SameService(_translation, area) &&
                (area != TranslationArea.Incoming || previous.Incoming.ShowOriginal == options.ShowOriginal)) continue;
            var key = _translation.KeyFor(options.Mode);
            var translator = TranslatorFor(options);
            Func<string, CancellationToken, Task<string>>? translate = options.Mode == TranslationMode.Off
                ? null : (line, ct) => translator.TranslateAsync(options, key, line, ct);
            switch (area)
            {
                case TranslationArea.Captions:
                    _speech.ConfigureTranslation(translate, keepHistory: options.Mode != TranslationMode.Baidu);
                    break;
                case TranslationArea.Incoming:
                    Chat.ConfigureIncomingTranslation(translate, options.Mode == TranslationMode.Google, options.ShowOriginal);
                    break;
                case TranslationArea.Draft:
                    Chat.ConfigureDraftTranslation(translate, options.Mode == TranslationMode.Google);
                    break;
            }
        }
        UpdateSpeech();
    }

    private void ShowModelHelp()
    {
        if (_speech.Listening || _speech.Installing) return;
        var dialog = new ModelHelpWindow(_model) { Owner = this };
        if (_speech.Error is { } failure && !_speech.StreamError) dialog.Hint.Text = failure + " 可按上方步骤手动安装。";
        dialog.ShowDialog();
        if (!_exiting) _speech.RefreshModel();
    }

    private async void SpeechRequested()
    {
        if (_preparingFfmpeg != null) return;
        if (_speech.Installing) { _speech.CancelDownload(); return; }
        if (!_speech.Installed)
        {
            var info = _model.InstallInfo;
            if (MessageBox.Show(this,
                $"下载并安装「{_model.DisplayName}」？\n\n含本机识别组件，首次下载{info.DownloadSize}，安装后{info.InstalledSize}。\n已有的完整文件将复用。\n\n安装目录\n{info.Folder}",
                "下载语音模型", MessageBoxButton.OKCancel, MessageBoxImage.Question, MessageBoxResult.Cancel)
                != MessageBoxResult.OK || _exiting) return;
            await _speech.InstallAsync();
            if (!_exiting && _speech.Installed) Toast("语音模型已就绪");
            else if (!_exiting && _speech.Error != null && IsVisible && _page == Screen.Settings)
                ShowModelHelp();
            else if (!_exiting && _speech.Error != null) Toast("语音模型下载失败，可在设置中查看手动安装步骤");
            return;
        }
        if (_speech.Listening)
        {
            _speech.Stop();
            if (_settingsFromStrip) Navigate(Screen.Chat, inputOnly: true);
            return;
        }
        if (_session?.Room.IsLive == true) await PrepareFfmpegAsync(startCaptions: true);
    }

    private void StopCaptions(object sender, RoutedEventArgs e) => _speech.Stop();

    private void ExpandCaptionsClick(object sender, RoutedEventArgs e) => ToggleCaptionList();

    private void ToggleCaptionList()
    {
        if (!_speech.Listening) return;
        _captionWheelDelta = 0;
        _captionsExpanded = !_captionsExpanded;
        if (!_captionsExpanded) _speech.ResumeCaptions();
        UpdateSpeech();
        if (_captionsExpanded) Dispatcher.InvokeAsync(() => _desktop?.KeepOnScreen(), DispatcherPriority.Loaded);
    }

    private void CaptionReviewChanged()
    {
        if (!_captionsExpanded) return;
        if (!CaptionRows.Reviewing) _speech.ResumeCaptions();
        UpdateSpeech();
    }

    private void CaptionWheel(object sender, MouseWheelEventArgs e)
    {
        if (!_speech.Listening || _captionsExpanded) return;
        e.Handled = true;
        // 高精度触控板会把一次滚动拆成多个小增量。
        if (Math.Sign(e.Delta) != Math.Sign(_captionWheelDelta)) _captionWheelDelta = 0;
        _captionWheelDelta += e.Delta;
        int steps = _captionWheelDelta / Mouse.MouseWheelDeltaForOneLine;
        _captionWheelDelta %= Mouse.MouseWheelDeltaForOneLine;
        _speech.ScrollCaptions(steps);
    }

    private void ResumeCaptionsClick(object sender, RoutedEventArgs e)
    {
        _captionWheelDelta = 0;
        if (_captionsExpanded) CaptionRows.Resume();
        _speech.ResumeCaptions();
    }

    private void UpdateSpeech()
    {
        if (_exiting) return;
        if (_page == Screen.Settings) Settings.ShowSpeech(_speech, _session?.Room.IsLive == true);
        string label = _preparingFfmpeg != null ? "取消安装 FFmpeg" :
            _session == null ? "字幕设置" : _speech.Listening ? "关闭字幕" :
            !_speech.Installed ? "安装字幕模型" : "开启字幕";
        if (!Equals(CaptionButton.ToolTip, label)) SetActionState(CaptionButton, _speech.Listening, label);
        var layout = new CaptionLayout(_inputOnly, _compact, _speech.Listening, _speech.StreamError, Chat.ExtraRowsHeight);
        bool visible = _page == Screen.Chat && layout.Visible;
        if (_inputOnly && Captions.Visibility == Visibility.Visible && !visible && _speech.StreamError)
            Toast(_speech.Error ?? "语音转写已停止");
        Captions.Visibility = VisibleWhen(visible);
        if (!visible || !_speech.Listening) _captionsExpanded = false;
        if (!_captionsExpanded && CaptionRows.Visibility == Visibility.Visible)
        {
            CaptionRows.Visibility = Visibility.Collapsed;
            CaptionRows.Reset();
        }
        if (_page == Screen.Chat && !_inputOnly)
        {
            double minimum = layout.MinimumHeight(_captionsExpanded);
            if (MinHeight != minimum)
            {
                // 扩大窗口后再挂载列表，收起时先移除列表。不要在系统同步缩放期间重入字幕布局。
                _arranging = true;
                if (minimum < MinHeight) MinHeight = minimum;
                Height = Math.Max(minimum, _settings.Height);
                MinHeight = minimum;
                _arranging = false;
            }
        }
        ExpandCaptions.Visibility = VisibleWhen(_speech.Listening);
        string expandLabel = _captionsExpanded ? "收起字幕列表" : "展开字幕列表";
        if (!Equals(ExpandCaptions.ToolTip, expandLabel))
        {
            ExpandCaptions.Content = _captionsExpanded ? "\uE70E" : "\uE70D";
            SetActionState(ExpandCaptions, _captionsExpanded, expandLabel);
        }
        bool google = visible && _translation.Captions.Mode == TranslationMode.Google &&
            (_captionsExpanded ? _speech.CaptionLines.Any(line => line.Translation != null) : _speech.Translation != null);
        GoogleBadge.Visibility = VisibleWhen(google ||
            _page == Screen.Chat && !_inputOnly && _translation.Incoming.Mode == TranslationMode.Google);
        Chat.Margin = google && _inputOnly && !_captionsExpanded ? new Thickness(0, -6, 0, -6) : default;
        double listHeight = _captionsExpanded
            ? layout.ListHeight(Height, GoogleBadge.Visibility == Visibility.Visible, Chat.Alert.Visibility == Visibility.Visible) : 0;
        double stripHeight = layout.StripHeight + listHeight + (_captionsExpanded && google ? 12 : 0);
        if (_inputOnly && (Height != stripHeight || MaxHeight != stripHeight))
        {
            // 先解除原来的高度限制，避免系统在缩小时把高度钳制到普通窗口的最小值。
            MinHeight = 0;
            MaxHeight = stripHeight;
            MinHeight = Height = stripHeight;
        }
        if (!visible || !_speech.Listening) _captionWheelDelta = 0;
        if (!visible) return;
        CaptionText.Visibility = VisibleWhen(!_captionsExpanded);
        if (_captionsExpanded)
        {
            CaptionRows.Height = listHeight;
            CaptionRows.Visibility = Visibility.Visible;
            CaptionRows.Display(_speech);
            ResumeCaptions.Visibility = VisibleWhen(CaptionRows.Reviewing);
            CaptionTranslationMark.Visibility = Visibility.Collapsed;
            CaptionLabel.Visibility = Visibility.Visible;
            bool baidu = _translation.Captions.Mode == TranslationMode.Baidu;
            CaptionLabel.Text = baidu ? "百度 · 回看仅原文" : CaptionRows.Reviewing ? "字幕回看" : "实时字幕";
            CaptionLabel.ToolTip = _speech.TranslationError ?? (baidu
                ? TranslationWindow.BaiduCaptionNotice : "上滚回看字幕，下滚至底部恢复跟随");
            return;
        }
        int behind = _speech.CaptionsBehind;
        bool reviewing = behind > 0;
        ResumeCaptions.Visibility = VisibleWhen(reviewing);
        CaptionLabel.Visibility = VisibleWhen(!_inputOnly && (!reviewing || !_compact));
        CaptionLabel.Text = reviewing ? $"{behind} 句前" : "字幕";
        CaptionLabel.ToolTip = "上滚回看字幕，下滚返回最新一句";
        var text = _speech.Error ?? _speech.Caption;
        var translated = _speech.Translation;
        GoogleDetails.Visibility = VisibleWhen(google);
        CaptionTranslationMark.Visibility = VisibleWhen(translated != null);
        if (translated != null && !reviewing) CaptionLabel.Visibility = Visibility.Collapsed;
        var original = _speech.TranslationOriginal;
        var pair = translated == null ? text : translated + Environment.NewLine + original;
        if (_speech.TranslationError is { } message) pair += Environment.NewLine + message;
        CaptionDetails.Text = !_speech.Listening ? text : pair + Environment.NewLine +
            (reviewing ? $"{behind} 句前 · 上滚回看，下滚前进" : "上滚回看字幕，下滚回到实时");
        CaptionText.Foreground = (Brush)FindResource(_speech.Error == null ? "Ink" : "Gold");
        CaptionText.TextWrapping = layout.SingleLine || translated != null ? TextWrapping.NoWrap : TextWrapping.Wrap;
        CaptionText.MaxHeight = layout.SingleLine ? 18 : 36;
        if (translated != null)
        {
            bool both = _translation.Captions.ShowOriginal && !layout.SingleLine;
            var line = layout with { Compact = both || layout.SingleLine };
            CaptionText.TextWrapping = line.SingleLine ? TextWrapping.NoWrap : TextWrapping.Wrap;
            CaptionText.Text = line.Fit(translated, Width - 44) +
                (both ? Environment.NewLine + line.Fit(original, Width - 44) : "");
        }
        else CaptionText.Text = reviewing ? text.ReplaceLineEndings(" ") : layout.Fit(text, Width - 24);
    }

    private async void SendMessage(LiveEmoticon? emoticon)
    {
        var session = _session;
        if (session == null || Chat.Sending) return;
        if (_account == null) { OpenLogin(); return; }
        var text = emoticon == null ? Chat.Draft.Trim() : "";
        if (emoticon == null && text.Length == 0) { Toast("请输入弹幕内容"); Chat.Compose(); return; }
        Chat.BeginSend(emoticon != null);
        try
        {
            if (emoticon != null) await _client.SendEmoticonAsync(session.Room.RoomId, emoticon, _lifetime.Token);
            else await _client.SendAsync(session.Room.RoomId, text, _lifetime.Token);
        }
        catch (Exception error)
        {
            if (_session != session || _exiting) return;
            Chat.EndSend(success: false);
            if (Feedback.NeedsLogin(error))
            {
                SessionExpired();
                if (IsVisible && _page == Screen.Chat) OpenLogin();
                Toast("登录已失效，草稿已保留");
            }
            else Toast(error is BilibiliException ? Feedback.Describe(error) : "发送结果未确认，请检查直播间后再试");
            return;
        }
        if (_session != session || _exiting) return;
        Chat.EndSend(success: true);
        if (_inputOnly && IsVisible)
        {
            Dismiss();
            Chat.ShowSendConfirmation(true);
            _noticeTimer.Start();
        }
        else Toast(emoticon == null ? "弹幕已提交" : "表情已提交");
    }

    private void OpenLogin()
    {
        if (Chat.Sending) { Toast("请等待本次发送完成"); return; }
        _loginFrom = _page;
        _loginFromStrip = _inputOnly;
        Navigate(Screen.Login);
    }

    private void Navigate(Screen destination, bool inputOnly = false)
    {
        if (_page == Screen.Login) Login.Stop();
        if (_page == Screen.Rooms && destination != Screen.Rooms)
        {
            Rooms.StopLoading();
            _selecting?.Cancel();
            _selecting = null;
        }
        if (destination == Screen.Chat && _session == null) destination = Screen.Rooms;
        if (destination == Screen.Settings && _page != Screen.Settings) _settingsFromStrip = _inputOnly;
        Dismiss();
        _page = destination;
        ApplyAppearance();
        bool chat = _page == Screen.Chat;
        if (_inputOnly != (chat && inputOnly)) _captionsExpanded = false;
        _inputOnly = chat && inputOnly;
        _arranging = true;
        Width = chat ? _settings.Width : 336;
        if (!_inputOnly)
        {
            MaxHeight = double.PositiveInfinity;
            MinHeight = 160;
            Height = chat ? _settings.Height : destination == Screen.Settings
                ? Math.Min(864, SystemParameters.WorkArea.Height) : 448;
        }
        _arranging = false;
        Header.Visibility = VisibleWhen(!_inputOnly);
        StripHandle.Visibility = VisibleWhen(_inputOnly);
        StripHandle.ToolTip = $"{_session?.Room.Name} · 拖动移动，右键打开菜单，双击或 Esc 还原";
        Chat.Input.ToolTip = _inputOnly ? $"发送到 {_session?.Room.Name} · Esc 还原窗口" : null;
        Notice.Margin = _inputOnly ? new Thickness(6, 0, 6, 0) : new Thickness(12, 0, 12, 57);
        Notice.VerticalAlignment = _inputOnly ? VerticalAlignment.Center : VerticalAlignment.Bottom;
        Chat.Visibility = VisibleWhen(chat);
        Settings.Visibility = VisibleWhen(_page == Screen.Settings);
        Login.Visibility = VisibleWhen(_page == Screen.Login);
        Rooms.Visibility = VisibleWhen(_page == Screen.Rooms);
        PageTitle.Text = _page switch
        {
            Screen.Login => "扫码登录",
            Screen.Settings => "窗口设置",
            Screen.Rooms when _session == null => "浮幕 · 选择直播间",
            _ => "选择直播间"
        };
        if (_desktop != null)
        {
            _desktop.ResizeEnabled = chat;
            _desktop.HorizontalResizeOnly = _inputOnly;
        }
        UpdateLayoutMode();
        switch (_page)
        {
            case Screen.Rooms: Rooms.Open(_client, _settings, _account, _session?.Room.RoomId ?? 0, _restoring != null); break;
            case Screen.Login: if (IsVisible) Login.Start(); break;
            case Screen.Settings:
                Settings.Open(_settings, _account, _hotKeyActive);
                UpdatePresence();
                Settings.ShowSpeech(_speech, _session?.Room.IsLive == true);
                break;
            case Screen.Chat:
                Chat.Focus();
                if (_inputOnly) Chat.Compose();
                break;
        }
        Dispatcher.InvokeAsync(() => _desktop?.KeepOnScreen(), DispatcherPriority.Loaded);
    }

    private static Visibility VisibleWhen(bool condition) => condition ? Visibility.Visible : Visibility.Collapsed;

    private void UpdateLayoutMode()
    {
        bool chat = _page == Screen.Chat;
        bool back = _page != Screen.Rooms || _session != null;
        // 字幕临时拉高小窗时，不切换标题、分类和字体，避免整屏弹幕重新换行。
        _compact = chat && !_inputOnly && (Width < 280 || _settings.Height < 260);
        Chat.Configure(_settings, _compact, _inputOnly);
        UpdateSpeech();
        SectionTitle.Visibility = VisibleWhen(!chat);
        Mark.Visibility = VisibleWhen(!back);
        BackButton.Visibility = VisibleWhen(!chat && back);
        RoomButton.Visibility = Grip.Visibility = VisibleWhen(chat && !_inputOnly);
        RoomStatus.Visibility = VisibleWhen(chat && !_compact);
        PinButton.Visibility = MiniButton.Visibility = CaptionButton.Visibility = SettingsButton.Visibility =
            VisibleWhen(!_inputOnly && _page is Screen.Rooms or Screen.Chat);
        PinButton.Width = MiniButton.Width = CaptionButton.Width = SettingsButton.Width = HideButton.Width =
            Width < 300 ? 26 : Width < 360 ? 28 : 30;
        MiniButton.IsEnabled = _session != null;
        MiniButton.ToolTip = _session == null ? "进入直播间后可使用迷你模式" : "迷你模式 · 只保留输入条和字幕，按 Esc 还原";
        Header.Height = _compact ? 38 : chat ? 55 : 49;
        Header.BorderThickness = new Thickness(0, 0, 0, chat && !_compact ? 0 : 1);
        AvatarButton.Visibility = VisibleWhen(chat && !_inputOnly && Width >= (_compact ? 260 : 290));
        Avatar.Height = Avatar.Width = _compact ? 23 : 34;
        Number.Visibility = VisibleWhen(Width >= 336);
        RoomName.FontSize = _compact ? 13 : 15;
    }

    private void UpdateSampling() =>
        _backdrop.SetActive(!_exiting && IsVisible && _settings.Theme == WindowTheme.FollowBackground);

    private void RefreshSystemTheme()
    {
        if (!_exiting && _settings.Theme == WindowTheme.FollowSystem) ApplyAppearance();
    }

    private void ApplyAppearance()
    {
        bool light = _settings.Theme switch
        {
            WindowTheme.Light => true,
            WindowTheme.FollowSystem => WindowsTheme.ReadIsLight(),
            WindowTheme.FollowBackground => _backdrop.IsLight,
            _ => false
        };
        ThemePalette.Apply(this, light);
        ThemePalette.Apply(RoomButton.ContextMenu, light);
        ThemePalette.Apply(StripHandle.ContextMenu, light);
        Settings.SetLightTheme(light);
        bool content = _page is Screen.Rooms or Screen.Chat;
        // 设置与登录保留独立衬底，确保全透明状态下能看清开关和扫码提示。
        int opacity = content ? _settings.Opacity : Math.Max(85, _settings.Opacity);
        var color = ThemePalette.Background(light);
        color.A = (byte)(opacity * 255 / 100);
        var background = new SolidColorBrush(color);
        Frame.Background = background;
        Frame.Visibility = VisibleWhen(opacity > 0);
        HitArea.Visibility = VisibleWhen(opacity == 0);
        double foregroundOpacity = content ? _settings.ForegroundOpacity / 100d : 1;
        bool highContrast = content && _settings.HighContrast;
        TextContrastEffect.Apply(ForegroundLayer, highContrast, foregroundOpacity, light);
        Chat.EmojiPanel.ApplyAppearance(light, background, foregroundOpacity, highContrast);
        if (Captions.IsVisible) UpdateSpeech();
    }

    private void UpdateHoverFrame()
    {
        // 缩放边缘收不到 WPF 的鼠标事件，只在指针经过这些区域时补查位置。
        bool visible = !_exiting && IsVisible && IsLoaded && WindowState != WindowState.Minimized;
        bool overGap = visible && !IsMouseOver && _desktop?.IsPointerInside() == true;
        _hoverTimer.IsEnabled = overGap;
        HoverFrame.Visibility = VisibleWhen(visible && (IsMouseOver || overGap));
    }

    private static void SetActionState(Button button, bool active, string label)
    {
        button.SetResourceReference(Control.ForegroundProperty, active ? "Mint" : "Muted");
        if (active) button.SetResourceReference(Control.BackgroundProperty, "AccentPanel");
        else button.ClearValue(Control.BackgroundProperty);
        button.ToolTip = label;
        System.Windows.Automation.AutomationProperties.SetName(button, label);
    }

    private void ApplySettings()
    {
        UpdatePresence();
        Topmost = _settings.OnTop;
        SetActionState(PinButton, Topmost, Topmost ? "取消固定" : "固定窗口（置顶）");
        UpdateSampling();
        ApplyAppearance();
        Chat.Configure(_settings, _compact, _inputOnly);
        if (IsLoaded) ScheduleSave();
    }

    protected override void OnStateChanged(EventArgs e)
    {
        if (WindowState == WindowState.Maximized) WindowState = WindowState.Normal;
        base.OnStateChanged(e);
    }

    private void WindowSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (_arranging || !IsLoaded || _page != Screen.Chat || WindowState != WindowState.Normal) return;
        if (_inputOnly)
        {
            if (e.WidthChanged) UpdateSpeech();
            return;
        }
        _settings.Width = e.NewSize.Width;
        // 展开列表时为小窗临时增加高度，收起后仍使用用户自己拖出的尺寸。
        if (e.NewSize.Height > MinHeight || _settings.Height >= MinHeight)
            _settings.Height = e.NewSize.Height;
        UpdateLayoutMode();
        ScheduleSave();
    }

    private void WindowMoved(object? sender, EventArgs e)
    {
        if (_desktop == null || !IsVisible || WindowState != WindowState.Normal || _exiting) return;
        _settings.Left = Left;
        _settings.Top = Top;
        ScheduleSave();
    }

    private void ResetBounds()
    {
        _settings.Width = 336;
        _settings.Height = 448;
        Left = SystemParameters.WorkArea.Left + (SystemParameters.WorkArea.Width - Width) / 2;
        Top = SystemParameters.WorkArea.Top + (SystemParameters.WorkArea.Height - Height) / 2;
        Navigate(_session == null ? Screen.Rooms : Screen.Chat);
        ScheduleSave();
    }

    private void DragWindow(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount != 1 || e.LeftButton != MouseButtonState.Pressed || Mouse.Captured != null ||
            !WindowDrag.CanStart(this, e.OriginalSource as DependencyObject)) return;
        // 在 ListBoxItem 捕获鼠标之前交给系统移动，滚轮和滚动条仍由列表处理。
        e.Handled = true;
        DragMove();
    }

    private void StripHandleClick(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2) Navigate(Screen.Chat);
    }

    private void Back()
    {
        if (_page == Screen.Chat)
        {
            if (Chat.CloseComposer()) return;
            if (_captionsExpanded) ToggleCaptionList();
            else if (_inputOnly) Navigate(Screen.Chat);
            return;
        }
        if (_page == Screen.Login) Navigate(_loginFrom, _loginFromStrip);
        else if (_session != null) Navigate(Screen.Chat, _page == Screen.Settings && _settingsFromStrip);
        else Navigate(Screen.Rooms);
    }

    private void OnWindowKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape) { Back(); e.Handled = true; }
        else if (e.Key == Key.Enter && _page == Screen.Chat && e.OriginalSource is not (ButtonBase or TextBox))
        {
            Chat.Compose();
            e.Handled = true;
        }
    }

    private void PinClick(object sender, RoutedEventArgs e) { _settings.OnTop = !_settings.OnTop; ApplySettings(); }
    private void SettingsClick(object sender, RoutedEventArgs e) => Navigate(Screen.Settings);
    private void BackClick(object sender, RoutedEventArgs e) => Back();
    private void RoomsClick(object sender, RoutedEventArgs e) => Navigate(Screen.Rooms);
    private void MiniClick(object sender, RoutedEventArgs e) => Navigate(Screen.Chat, inputOnly: true);
    private void HideClick(object sender, RoutedEventArgs e) => ToggleWindow();

    private void ToggleFromDesktop()
    {
        // Windows consumes a registered shortcut before WPF receives PreviewKeyDown.
        if (Settings.Recording) Settings.CancelRecording();
        else ToggleWindow();
    }

    private void ToggleWindow()
    {
        if (IsVisible)
        {
            RoomButton.ContextMenu.IsOpen = StripHandle.ContextMenu.IsOpen = false;
            foreach (var dialog in OwnedWindows.OfType<Window>().ToArray()) dialog.Close();
            Dismiss();
            Login.Stop();
            Hide();
        }
        else RestoreWindow();
    }

    internal void RestoreWindow()
    {
        if (_exiting || Dispatcher.HasShutdownStarted) return;
        bool hidden = !IsVisible;
        if (hidden) Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        RefreshSystemTheme();
        _desktop?.KeepOnScreen();
        Activate();
        OwnedWindows.OfType<Window>().FirstOrDefault()?.Activate();
        UpdateHoverFrame();
        if (hidden && _page == Screen.Login) Login.Start();
    }

    private void CopyRoomInfo(string text, string confirmation)
    {
        try
        {
            Clipboard.SetText(text);
            Toast(confirmation);
        }
        catch (ExternalException)
        {
            Toast("剪贴板正忙，请稍后重试。");
        }
    }

    private void OpenUrl(string url)
    {
        try
        {
            using var browser = Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch (Exception error) when (error is Win32Exception or InvalidOperationException)
        {
            Toast($"无法打开默认浏览器，请手动访问 {url}");
        }
    }

    private async void RunUpdate(bool manual)
    {
        if (_exiting || _updating || (!manual && !_settings.CheckForUpdates)) return;
        _updating = true;
        Rooms.ShowUpdate(_available?.Version, busy: true);
        var token = _lifetime.Token;
        string? status = null;
        try
        {
            if (!manual || _available == null)
            {
                Settings.ShowUpdate("检查中…", busy: true);
                var next = await _updates.CheckAsync(manual, token);
                if (_exiting) return;
                if (next == null)
                {
                    if (manual) status = "当前已是最新版本";
                    return;
                }
                if (_available?.Version >= next.Version) return;
                _available = next;
                return;
            }

            var update = _available;
            Settings.ShowUpdate("下载中…", "正在下载并校验完整安装包", busy: true);
            var path = await _updates.DownloadAsync(update, token);
            if (_exiting || !IsVisible || _page != Screen.Settings) return;
            if (Chat.Sending || _speech.Installing || _preparingFfmpeg != null)
            {
                status = "请等待发送或安装完成后再更新";
                return;
            }
            if (MessageBox.Show(this, $"安装浮幕 v{update.Version}？\n\n浮幕将退出，当前字幕和未发送的草稿会清空。登录、设置和模型会保留。",
                "更新浮幕", MessageBoxButton.OKCancel, MessageBoxImage.Information, MessageBoxResult.Cancel) != MessageBoxResult.OK ||
                _exiting) return;
            UpdateClient.Launch(path, update);
            Exit();
        }
        catch (Exception) when (token.IsCancellationRequested) { }
        catch (Exception error) when (error is InvalidOperationException or IOException or Win32Exception
            or UnauthorizedAccessException or CryptographicException)
        {
            if (manual)
            {
                status = error is InvalidOperationException ? error.Message : "无法启动更新，请检查安装包及文件权限";
                _available = null;
            }
        }
        finally
        {
            _updating = false;
            if (!_exiting) ShowUpdateStatus(status);
        }
    }

    private void ShowUpdateStatus(string? status)
    {
        var version = _available?.Version;
        Rooms.ShowUpdate(version);
        UpdateDot.Visibility = VisibleWhen(version != null);
        SettingsButton.ToolTip = version == null ? "设置" : $"设置 · 可更新至 v{version}";
        Settings.ShowUpdate(version == null ? "检查更新" : $"更新至 {version}", status);
    }

    private void Toast(string message)
    {
        if (!IsVisible || _exiting) return;
        Dismiss();
        NoticeText.Text = message;
        Notice.Visibility = Visibility.Visible;
        _noticeTimer.Start();
    }

    private void Dismiss()
    {
        _noticeTimer.Stop();
        Chat.ShowSendConfirmation(false);
        Notice.Visibility = Visibility.Collapsed;
    }

    private void ScheduleSave()
    {
        _saveTimer.Stop();
        _saveTimer.Start();
    }

    private void Save()
    {
        _saveTimer.Stop();
        try { _store.SaveSettings(_settings); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Toast("设置保存失败，请检查目录权限");
        }
    }

    private void Exit()
    {
        _exiting = true;
        Close();
    }

    private void WindowClosing(object? sender, CancelEventArgs e)
    {
        if (!_exiting && !Dispatcher.HasShutdownStarted)
        {
            e.Cancel = true;
            if (IsVisible) ToggleWindow();
            return;
        }
        _exiting = true;
        _hoverTimer.Stop();
        _backdrop.SetActive(false);
        Chat.ClosePicker();
        _lifetime.Cancel();
        _updateTimer.Stop();
        _updates.Dispose();
        _speech.CancelDownload();
        _speech.Stop();
        _localTranslation.Dispose();
        _onlineTranslation.Dispose();
        _selecting?.Cancel();
        _restoring?.Cancel();
        StopConnection();
        Rooms.Reset();
        Login.Stop();
        Save();
        _desktop?.Dispose();
        _client.Dispose();
        _lifetime.Dispose();
    }
}
