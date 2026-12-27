using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using DanmakuLite.Effects;
using DanmakuLite.Interop;
using DanmakuLite.Models;
using DanmakuLite.Shell;
using DanmakuLite.Themes;
using DanmakuLite.Translation;
using DanmakuLite.Updates;
using DanmakuLite.Views;

namespace DanmakuLite;

public partial class MainWindow : Window
{
    private readonly LocalStore _store;
    private readonly AppSettings _settings;
    private readonly BilibiliClient _client = new();
    private readonly PresenceMonitor _presence;
    private readonly CaptionSetup _captions;
    private readonly TranslationCoordinator _translations;
    private SpeechController Speech => _captions.Speech;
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
    private Screen _page;
    private Screen _loginFrom;
    private bool _compact;
    private bool _inputOnly;
    private SettingsWindowPlacement? _settingsOrigin;
    internal Screen Page => _page;
    internal RoomSession? Session => _session;
    internal CancellationToken Lifetime => _lifetime.Token;
    internal bool ClosingDown => _exiting;
    internal bool SettingsFromStrip => _settingsOrigin?.StripWidth != null;
    private bool _loginFromStrip;
    private bool _hotKeyActive;
    private bool _arranging;
    private bool _exiting;

    public MainWindow() : this(new LocalStore())
    {
    }

    internal MainWindow(LocalStore store)
    {
        _store = store;
        _settings = _store.ReadSettings();
        _backdrop = new BackdropMonitor(this);
        _backdrop.Changed += ApplyAppearance;
        InitializeComponent();
        _captions = new CaptionSetup(this, _settings, _client);
        _captions.PreparationChanged += UpdateSpeech;
        _translations = new TranslationCoordinator(this, _store, Speech);
        _translations.Changed += UpdateSpeech;
        _presence = new PresenceMonitor(_client.MaintainPresenceAsync, Settings.ShowPresence, Settings.ShowEntrance);
        long? CurrentRoom() => _page == Screen.Chat && !_exiting ? _session?.Room.RoomId : null;
        var roomMenu = new RoomMenu(CurrentRoom, OpenUrl, CopyText);
        Chat.Workspace.Actions.OpenRequested += OpenUrl;
        Chat.Workspace.Actions.CopyRequested += CopyText;
        RoomButton.ContextMenu = roomMenu;
        AvatarButton.Click += (_, _) => roomMenu.OpenRoom();
        StripHandle.ContextMenu = new RoomMenu(CurrentRoom, OpenUrl, CopyText, () => Navigate(Screen.Chat));
        Header.ContextMenu = HeaderActions.Menu;
        HeaderActions.ActionRequested += ExecuteShortcut;
        Chat.SplitChanged += UpdateShortcuts;
        Chat.ReadActionChanged += UpdateReadShortcut;
        Chat.SubscriptionsEdited += SavePresetChange;
        Chat.Workspace.Commands.Notice += Toast;
        Captions.ContextMenu = new ContextMenu();
        Captions.ContextMenuOpening += (_, _) => Chat.Workspace.Commands.PopulateTool(FeedGroup.Captions, Captions.ContextMenu);
        Chat.Workspace.PanelsChanged += () =>
        {
            // 等待分栏的 SizeChanged 返回，再切换字幕条与独立字幕面板。
            Dispatcher.InvokeAsync(() =>
            {
                if (_exiting || _page != Screen.Chat) return;
                ArrangeShortcuts();
                UpdateSpeech();
            }, DispatcherPriority.Loaded);
        };
        Settings.Shortcuts.OpenActions.Click += (_, _) => HeaderActions.OpenMenu(Settings.Shortcuts.OpenActions);
        Chat.PauseChanged += UpdatePauseShortcut;
        foreach (var menu in new[] { roomMenu, StripHandle.ContextMenu })
        {
            var item = new MenuItem { Header = "设置", Icon = "\uE713" };
            item.Click += (_, _) => Navigate(Screen.Settings);
            menu.Items.Add(item);
        }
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
        Chat.PinFailed += Toast;
        Chat.Composer.EmojiPanel.LoadItems = _client.GetEmoticonsAsync;
        Chat.Composer.EmojiPanel.SessionExpired += SessionExpired;
        Login.Confirmed += SignedIn;
        Settings.AccountRequested += AccountAction;
        Settings.Changed += ApplySettings;
        // 分类页总是单栏，换模式或重置后直接展示工作台。
        Settings.WorkspaceRequested += () => Chat.Tabs.SelectAll();
        Chat.LayoutEdited += layout =>
        {
            _settings.ChatLayout = layout;
            SavePresetChange();
        };
        Chat.ShowComposerChanged += show =>
        {
            _settings.ShowComposer = show;
            SavePresetChange();
        };
        Chat.OnlyUnreadChanged += onlyUnread =>
        {
            _settings.OnlyUnread = onlyUnread;
            UpdateShortcuts();
            ScheduleSave();
        };
        Speech.Changed += UpdateSpeech;
        Captions.LayoutRequested += () =>
        {
            UpdateSpeech();
            if (Captions.Expanded)
                Dispatcher.InvokeAsync(() => _desktop?.KeepOnScreen(), DispatcherPriority.Loaded);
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
        _translations.Configure();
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
        Chat.Composer.ClosePicker();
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
        Speech.Stop();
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
            if (history == null) Speech.Stop();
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
        Speech.Stop();
        StopConnection();
        _session = null;
        UpdatePresence();
        Chat.Attach(0, new MessageTimeline());
        UpdateRoomHeader(null);
    }

    private void UpdateRoomHeader(Room? room)
    {
        Avatar.Url = room?.Avatar;
        Avatar.NameText = room?.Name;
        RoomName.Text = room?.Name ?? "";
        Number.Text = room?.RoomId.ToString() ?? "";
        RoomDetails.SetRoom(room);
        RoomButton.ToolTip = RoomDetails.Hint("点击切换直播间，右键查看更多操作");
        AvatarButton.ToolTip = RoomDetails.Hint("点击打开直播间");
        StripHandle.ToolTip = RoomDetails.Hint("拖动移动，右键打开菜单，双击或 Esc 还原");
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
            UpdateRoomHeader(room);
            StateLabel.Text = label;
            SetLiveColor(session.IsConnected);
            UpdatePresence();
            Chat.Status(room.IsLive, _account != null, detail, retry);
            if (!room.IsLive && Speech.Listening) Speech.Stop();
            UpdateSpeech();
        }
        try
        {
            await session.RunAsync(status =>
            {
                string label = status.State switch
                {
                    RoomConnectionState.Offline => "未开播",
                    RoomConnectionState.Connecting => "连接中",
                    RoomConnectionState.Connected => "直播中",
                    RoomConnectionState.Disconnected => "已断开",
                    _ => throw new ArgumentOutOfRangeException(nameof(status))
                };
                string? detail = status.RetrySeconds > 0 ? $"连接中断，{status.RetrySeconds} 秒后重连" : null;
                UpdateState(label, detail, false);
            }, connection.Token, UpdateRoomHeader);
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
        _presence.Update(_settings.MaintainPresence && !_exiting, _account?.UserId ?? 0, roomId, _session);
    }

    private void SetLiveColor(bool live)
    {
        var key = live ? "Mint" : "Muted";
        Light.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, key);
        StateLabel.SetResourceReference(TextBlock.ForegroundProperty, key);
    }

    private void UpdateSpeech()
    {
        if (_exiting) return;
        if (_page == Screen.Settings) Settings.ShowSpeech(Speech, _session?.Room.IsLive == true);
        string label = _captions.Preparing ? "取消安装 FFmpeg" :
            _session == null ? "字幕设置" : Speech.Listening ? "关闭字幕" :
            !Speech.Installed ? "安装字幕模型" : "开启字幕";
        SetShortcut(ToolbarAction.Captions, label, Speech.Listening);
        var pane = _page == Screen.Chat && !_inputOnly ? Chat.Workspace.Captions : null;
        pane?.Display(Speech, label, _translations.Profile.Captions.Mode);
        var layout = new CaptionLayout(_inputOnly, _compact, pane == null && Speech.Listening,
            pane == null && Speech.StreamError, Chat.ExtraRowsHeight);
        bool visible = _page == Screen.Chat && layout.Visible;
        if (_inputOnly && Captions.Visibility == Visibility.Visible && !visible && Speech.StreamError)
            Toast(Speech.Error ?? "语音转写已停止");
        Captions.Prepare(Speech, visible);
        if (_page == Screen.Chat && !_inputOnly) ResizeForCaptions(layout.MinimumHeight(Captions.Expanded));

        bool google = Captions.ShowGoogleCredit(_translations.Profile.Captions.Mode);
        GoogleBadge.Visibility = VisibleWhen(google ||
            _page == Screen.Chat && !_inputOnly && _translations.Profile.Incoming.Mode == TranslationMode.Google);
        Chat.Margin = google && _inputOnly && !Captions.Expanded ? new Thickness(0, -6, 0, -6) : default;
        double listHeight = Captions.Expanded
            ? layout.ListHeight(Height, GoogleBadge.Visibility == Visibility.Visible, Chat.Alert.Visibility == Visibility.Visible)
            : 0;
        if (_inputOnly) ResizeStrip(layout.StripHeight + listHeight + (Captions.Expanded && google ? 12 : 0));
        Captions.Display(layout, _translations.Profile.Captions, Width, listHeight);
    }

    private void ResizeForCaptions(double minimum)
    {
        if (MinHeight == minimum) return;
        _arranging = true;
        try
        {
            if (minimum < MinHeight) MinHeight = minimum;
            Height = Math.Max(minimum, _settings.Height);
            MinHeight = minimum;
        }
        finally
        {
            _arranging = false;
        }
    }

    private void ResizeStrip(double height)
    {
        if (Height == height && MaxHeight == height) return;
        // 先解除高度限制，避免系统在缩小时把高度钳制到普通窗口的最小值。
        MinHeight = 0;
        MaxHeight = height;
        MinHeight = Height = height;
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
            Chat.Composer.ShowSendConfirmation(true);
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

    internal void Navigate(Screen destination, bool inputOnly = false)
    {
        if (_page == Screen.Login) Login.Stop();
        if (_page == Screen.Rooms && destination != Screen.Rooms)
        {
            Rooms.StopLoading();
            _selecting?.Cancel();
            _selecting = null;
        }
        if (destination == Screen.Chat && _session == null) destination = Screen.Rooms;
        bool pageChanged = _page != destination;
        bool enteringSettings = destination == Screen.Settings && _settingsOrigin == null;
        if (enteringSettings) _settingsOrigin = SettingsWindowPlacement.Capture(this, _inputOnly);
        // 从设置进入扫码页再返回时，继续使用第一次进入设置前的小窗位置和迷你模式。
        bool temporary = _settingsOrigin != null && destination is Screen.Settings or Screen.Login;
        Dismiss();
        _page = destination;
        ApplyAppearance();
        bool chat = _page == Screen.Chat;
        if (_inputOnly != (chat && inputOnly)) Captions.Collapse();
        _inputOnly = chat && inputOnly;
        if (pageChanged || !temporary) SizeForPage(temporary);
        Header.Visibility = VisibleWhen(!_inputOnly);
        StripHandle.Visibility = VisibleWhen(_inputOnly);
        Chat.Composer.Input.ToolTip = _inputOnly ? $"发送到 {_session?.Room.Name} · Esc 还原窗口" : null;
        Notice.Margin = _inputOnly ? new Thickness(6, 0, 6, 0) : new Thickness(12, 0, 12, 57);
        Notice.VerticalAlignment = _inputOnly ? VerticalAlignment.Center : VerticalAlignment.Bottom;
        Chat.Visibility = VisibleWhen(chat);
        Settings.Visibility = VisibleWhen(_page == Screen.Settings);
        Login.Visibility = VisibleWhen(_page == Screen.Login);
        Rooms.Visibility = VisibleWhen(_page == Screen.Rooms);
        PageTitle.Text = _page switch
        {
            Screen.Login => "扫码登录",
            Screen.Settings => "设置",
            Screen.Rooms when _session == null => "浮幕 · 选择直播间",
            _ => "选择直播间"
        };
        if (_desktop != null)
        {
            _desktop.ResizeEnabled = chat || _page == Screen.Settings;
            _desktop.HorizontalResizeOnly = _inputOnly;
        }
        UpdateLayoutMode();
        if (!temporary && _settingsOrigin != null)
        {
            // 等字幕和迷你模式确定实际高度后再还原，避免靠近下边缘时先按普通窗口高度收回。
            _settingsOrigin.Restore(this);
            _settingsOrigin = null;
        }
        switch (_page)
        {
            case Screen.Rooms: Rooms.Open(_client, _settings, _account, _session?.Room.RoomId ?? 0, _restoring != null); break;
            case Screen.Login: if (IsVisible) Login.Start(); break;
            case Screen.Settings:
                Settings.Open(_settings, _account, _hotKeyActive);
                if (enteringSettings) Settings.ScrollToTop();
                UpdatePresence();
                Settings.ShowSpeech(Speech, _session?.Room.IsLive == true);
                break;
            case Screen.Chat:
                Chat.Focus();
                if (_inputOnly) Chat.Compose();
                break;
        }
        Dispatcher.InvokeAsync(() => _desktop?.KeepOnScreen(), DispatcherPriority.Loaded);
    }

    private void SizeForPage(bool temporary)
    {
        _arranging = true;
        try
        {
            MinWidth = _page == Screen.Settings ? 320 : 240;
            if (_inputOnly)
            {
                Width = _settingsOrigin?.StripWidth ?? _settings.Width;
                return;
            }
            MaxHeight = double.PositiveInfinity;
            if (temporary)
            {
                // 先解除迷你模式、展开字幕的高度约束，再一次性移动并调整大小。
                MinHeight = 0;
                SettingsWindowPlacement.Center(this, _page == Screen.Settings
                    ? SettingsWindowPlacement.Preferred : SettingsWindowPlacement.Default);
                MinHeight = 160;
                return;
            }
            MinHeight = 160;
            Width = _page == Screen.Chat ? _settings.Width : SettingsWindowPlacement.Default.Width;
            Height = _page == Screen.Chat ? _settings.Height : SettingsWindowPlacement.Default.Height;
        }
        finally { _arranging = false; }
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
        UpdateShortcuts();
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
        var colors = light ? _settings.LightColors : _settings.DarkColors;
        ThemePalette.Apply(this, light, colors);
        ThemePalette.Apply(RoomButton.ContextMenu, light, colors);
        ThemePalette.Apply(StripHandle.ContextMenu, light, colors);
        ThemePalette.Apply(HeaderActions.Menu, light, colors);
        Settings.SetLightTheme(light);
        bool content = _page is Screen.Rooms or Screen.Chat;
        // 设置与登录保留独立衬底，确保全透明状态下能看清开关和扫码提示。
        int opacity = content ? _settings.Opacity : Math.Max(85, _settings.Opacity);
        var color = ThemePalette.Background(light, colors);
        color.A = (byte)(opacity * 255 / 100);
        var background = new SolidColorBrush(color);
        Frame.Background = background;
        Frame.Visibility = VisibleWhen(opacity > 0);
        HitArea.Visibility = VisibleWhen(opacity == 0);
        double foregroundOpacity = content ? _settings.ForegroundOpacity / 100d : 1;
        bool highContrast = content && _settings.HighContrast;
        TextContrastEffect.Apply(ForegroundLayer, highContrast, foregroundOpacity, light);
        Chat.Composer.EmojiPanel.ApplyAppearance(light, background, foregroundOpacity, highContrast, colors);
        Chat.Workspace.ApplyAppearance(light, background, foregroundOpacity, highContrast, colors);
        if (Captions.IsVisible) UpdateSpeech();
    }

    private void UpdateHoverFrame()
    {
        // 缩放边缘收不到 WPF 的鼠标事件，只在指针经过这些区域时补查位置。
        bool visible = !_exiting && IsVisible && IsLoaded && WindowState != WindowState.Minimized;
        bool overGap = visible && !IsMouseOver && _desktop?.IsPointerInside() == true;
        _hoverTimer.IsEnabled = overGap;
        HoverFrame.Visibility = VisibleWhen(visible && (IsMouseOver || overGap));
        ArrangeShortcuts();
    }

    private void ArrangeShortcuts() =>
        HeaderActions.Configure(_settings.Toolbar, _page, Width, HoverFrame.Visibility == Visibility.Visible, Chat.Workspace.IsSplit);

    private void SetShortcut(ToolbarAction action, string label, bool active = false, bool enabled = true) =>
        HeaderActions.UpdateAction(action, enabled, label, active);

    private void UpdatePauseShortcut() =>
        SetShortcut(ToolbarAction.Pause, Chat.Paused ? "继续滚动" : "暂停滚动", Chat.Paused, _session != null);

    private void UpdateReadShortcut() =>
        SetShortcut(ToolbarAction.MarkCurrentRead, "当前标签全部已读",
            enabled: _session != null && !Chat.Workspace.IsSplit && Chat.CanMarkCurrentRead);

    private void UpdateShortcuts()
    {
        bool room = _session != null;
        SetShortcut(ToolbarAction.Pin, _settings.OnTop ? "取消置顶" : "窗口置顶", _settings.OnTop);
        SetShortcut(ToolbarAction.Mini, room ? "迷你模式 · 按 Esc 还原" : "进入直播间后可使用迷你模式", enabled: room);
        SetShortcut(ToolbarAction.Composer, _settings.ShowComposer ? "收起发送框" : "展开发送框", _settings.ShowComposer);
        UpdatePauseShortcut();
        bool canFilter = _settings.CanFilterUnread;
        bool filtering = canFilter && _settings.OnlyUnread;
        SetShortcut(ToolbarAction.OnlyUnread, filtering ? "退出仅看未读" : "仅看未读", filtering, canFilter);
        SetShortcut(ToolbarAction.MarkRead, "全部已读 · 所有分类和浮窗", enabled: room && canFilter);
        UpdateReadShortcut();
        SetShortcut(ToolbarAction.AddPanel, Chat.Workspace.IsSplit ? "添加面板" : "添加标签", enabled: room);
        SetShortcut(ToolbarAction.Presets, $"切换到{_settings.AlternatePreset}模式");
        SetShortcut(ToolbarAction.Settings, _available == null ? "设置" : $"设置 · 可更新至 v{_available.Version}");
        SetShortcut(ToolbarAction.Hide, "隐藏到托盘");
        SetShortcut(ToolbarAction.Exit, "退出浮幕");
        ArrangeShortcuts();
    }

    private void ExecuteShortcut(ToolbarAction action)
    {
        switch (action)
        {
            case ToolbarAction.Pin:
                _settings.OnTop = !_settings.OnTop;
                if (_page == Screen.Settings) Settings.OnTop.IsChecked = _settings.OnTop;
                ApplySettings();
                break;
            case ToolbarAction.Mini:
                if (_session != null) Navigate(Screen.Chat, inputOnly: true);
                break;
            case ToolbarAction.Captions:
                _captions.Toggle();
                break;
            case ToolbarAction.Composer:
                _settings.ShowComposer = !_settings.ShowComposer;
                SavePresetChange();
                Chat.Configure(_settings, _compact, _inputOnly);
                if (_settings.ShowComposer && _page == Screen.Chat) Chat.Compose();
                break;
            case ToolbarAction.Pause:
                if (_session != null) Chat.TogglePause();
                break;
            case ToolbarAction.OnlyUnread:
                if (!_settings.CanFilterUnread) break;
                _settings.OnlyUnread = !_settings.OnlyUnread;
                if (_page == Screen.Settings) Settings.OnlyUnread.IsChecked = _settings.OnlyUnread;
                ApplySettings();
                break;
            case ToolbarAction.MarkRead:
                if (_session != null) Chat.MarkAllRead();
                break;
            case ToolbarAction.MarkCurrentRead:
                if (_session != null && !Chat.Workspace.IsSplit) Chat.MarkCurrentRead();
                break;
            case ToolbarAction.AddPanel:
                if (_session == null) break;
                if (_page != Screen.Chat || _inputOnly) Navigate(Screen.Chat);
                // 设置页的快捷菜单也能打开此入口，等聊天窗口恢复尺寸后再计算可拆分的分类。
                Dispatcher.InvokeAsync(() =>
                {
                    if (_exiting || _page != Screen.Chat || _session == null || !IsVisible) return;
                    HeaderActions.OpenPanelMenu(Chat.Workspace);
                }, DispatcherPriority.Loaded);
                break;
            case ToolbarAction.Presets:
                _settings.SwitchPreset(_settings.AlternatePreset);
                if (_page == Screen.Settings) Settings.LoadPreset(_settings);
                ApplySettings();
                Chat.Tabs.SelectAll();
                Toast($"已切换到{_settings.CurrentPreset}模式");
                break;
            case ToolbarAction.Settings:
                if (_page == Screen.Settings) Settings.ScrollToTop();
                else Navigate(Screen.Settings);
                break;
            case ToolbarAction.Hide:
                ToggleWindow();
                break;
            case ToolbarAction.Exit:
                Exit();
                break;
        }
    }

    private void ApplySettings()
    {
        Topmost = _settings.OnTop;
        UpdateShortcuts();
        UpdateSampling();
        ApplyAppearance();
        Chat.Configure(_settings, _compact, _inputOnly);
        UpdatePresence();
        _session?.SeedMissingStatistics();
        if (IsLoaded) ScheduleSave();
    }

    private void SavePresetChange()
    {
        if (_page == Screen.Settings) Settings.LoadPreset(_settings);
        UpdateShortcuts();
        ScheduleSave();
    }

    protected override void OnStateChanged(EventArgs e)
    {
        if (WindowState == WindowState.Maximized) WindowState = WindowState.Normal;
        base.OnStateChanged(e);
    }

    private void WindowSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (_arranging || !IsLoaded || WindowState != WindowState.Normal) return;
        if (_page == Screen.Settings && e.WidthChanged) ArrangeShortcuts();
        if (_page != Screen.Chat || _settingsOrigin != null) return;
        if (_inputOnly)
        {
            if (e.WidthChanged) UpdateSpeech();
            return;
        }
        // 系统工作区限制、切换 DPI 和展开字幕也会触发 SizeChanged，只有手动缩放才保存窗口大小。
        bool resizing = _desktop?.IsSizing == true;
        if (resizing)
        {
            if (e.WidthChanged) _settings.Width = e.NewSize.Width;
            if (e.HeightChanged && (e.NewSize.Height > MinHeight || _settings.Height >= MinHeight))
                _settings.Height = e.NewSize.Height;
        }
        UpdateLayoutMode();
        if (resizing) ScheduleSave();
    }

    private void WindowMoved(object? sender, EventArgs e)
    {
        if (_desktop == null || !IsVisible || WindowState != WindowState.Normal || _exiting ||
            _arranging || _settingsOrigin != null) return;
        _settings.Left = Left;
        _settings.Top = Top;
        ScheduleSave();
    }

    private void ResetBounds()
    {
        _settingsOrigin = null;
        _settings.Width = SettingsWindowPlacement.Default.Width;
        _settings.Height = SettingsWindowPlacement.Default.Height;
        Navigate(_session == null ? Screen.Rooms : Screen.Chat);
        SettingsWindowPlacement.Center(this, new Size(Width, Height));
        _settings.Left = Left;
        _settings.Top = Top;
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
            if (Captions.Expanded) Captions.ToggleList();
            else if (_inputOnly) Navigate(Screen.Chat);
            return;
        }
        if (_page == Screen.Login) Navigate(_loginFrom, _loginFromStrip);
        else if (_session != null) Navigate(Screen.Chat, _page == Screen.Settings && SettingsFromStrip);
        else Navigate(Screen.Rooms);
    }

    private void OnWindowKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.OemComma && Keyboard.Modifiers == ModifierKeys.Control && !Settings.Recording)
        {
            e.Handled = true;
            ExecuteShortcut(ToolbarAction.Settings);
        }
        else if (e.Key == Key.Escape) { Back(); e.Handled = true; }
        else if (e.Key == Key.Enter && _page == Screen.Chat && e.OriginalSource is not (ButtonBase or TextBox))
        {
            Chat.Compose();
            e.Handled = true;
        }
    }

    private void BackClick(object sender, RoutedEventArgs e) => Back();
    private void RoomsClick(object sender, RoutedEventArgs e) => Navigate(Screen.Rooms);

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
            HeaderActions.PanelMenu.IsOpen = HeaderActions.Menu.IsOpen = false;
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

    private void CopyText(string text, string confirmation)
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
            if (Chat.Sending || Speech.Installing || _captions.Preparing)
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
        HeaderActions.SetUpdate(version != null);
        UpdateShortcuts();
        Settings.ShowUpdate(version == null ? "检查更新" : $"更新至 {version}", status);
    }

    internal void Toast(string message)
    {
        if (!IsVisible || _exiting) return;
        Dismiss();
        NoticeText.Text = message;
        Notice.Visibility = Visibility.Visible;
        _noticeTimer.Start();
    }

    internal void Dismiss()
    {
        _noticeTimer.Stop();
        Chat.Composer.ShowSendConfirmation(false);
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

    internal void Exit()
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
        Chat.Workspace.CloseWindows();
        Chat.Composer.ClosePicker();
        _lifetime.Cancel();
        _updateTimer.Stop();
        _updates.Dispose();
        Speech.CancelDownload();
        Speech.Stop();
        _translations.Dispose();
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
