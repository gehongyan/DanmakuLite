using DanmakuLite.Desktop.Preview;
using DanmakuLite.Desktop.Views.Feed;
using DanmakuLite.Desktop.Views.Rooms;
using DanmakuLite.Desktop.Views.Settings;
using DanmakuLite.Services.Accounts;
using DanmakuLite.Services.Captions;
using DanmakuLite.Services.Rooms;
using DanmakuLite.Shell;

namespace DanmakuLite.Desktop.Shell;

// 只适配界面生命周期。连接、重试、消息路由、发送和在线状态由共享会话驱动。
internal sealed class DesktopShell : IRoomHost
{
    private readonly RoomCoordinator _connection;
    private readonly LoginPage _login = new();
    private SettingsPage? _preferences;
    private Screen _settingsFrom;
    private Screen _loginFrom;
    private bool _compact;

    internal DesktopShell(MainWindow window)
    {
        Window = window;
        Lifetime = Context.Lifetime;
        Desktop = new DesktopActions(window, Toast, Context.Demo);
        Picker = new RoomPicker(Context);
        Captions = new CaptionManager(window, Context, () => Session, Toast);
        Timeline = new ChatPage(window, Context, Desktop, Speech, Captions.Toggle, Toast);
        HistoryLimits.Apply(Timeline.Feed.Timeline, Settings);
        Diagnostics = new PerformanceHost(this);
        DanmakuLimitMonitor limits = Context.CreateLimits(Timeline.Composer.SetLengthLimit);
        Timeline.Composer.LimitRequested += limits.Request;
        _connection = Context.CreateRoom(this, ShowPresence, limits);
        Translations = new TranslationManager(Context, Timeline, Speech);
        Commands = new WindowCommands(this);
        Header = new WindowHeader(this);
        Picker.Selected += id => _ = _connection.SelectAsync(id);
        Picker.LoginRequested += OpenLogin;
        Picker.SessionExpired += SessionExpired;
        Picker.FavoritesChanged += ScheduleSave;
        _login.Login.Confirmed += SignedIn;
        Timeline.Retry += _connection.Reconnect;
        Timeline.Composer.Send += emote => _ = _connection.SendAsync(emote);
        Timeline.Composer.Login += OpenLogin;
        Timeline.Composer.Expired += SessionExpired;
        Timeline.ExpandComposer += () => Commands.Invoke(ToolbarAction.Composer, Header);
        Timeline.ExitUnreadFilter += () => Commands.Invoke(ToolbarAction.OnlyUnread, Header);
        Timeline.OpenCaptionSettings += () => Navigate(Screen.Settings);
        Timeline.Workspace.LayoutSaved += ScheduleSave;
        Timeline.CaptionHeightChanged += ScheduleSave;
        Timeline.Workspace.SettingsEdited += () =>
        {
            ApplySettings();
            if (Page == Screen.Settings)
            {
                _preferences?.UpdateMode();
            }
        };
        Timeline.Workspace.Rebuilt += Header.RefreshAvailability;
        Timeline.Feed.Updated += Header.Refresh;
        Captions.Changed += UpdateSpeech;
        Translations.Apply();
    }

    internal UpdateCoordinator? Updates { get; private set; }
    internal bool BusyForUpdate => Timeline.Sending || Speech.Installing || Captions.Preparing;

    internal void EnableUpdates()
    {
        Updates = new UpdateCoordinator(this);
        Updates.Start();
    }

    internal MainWindow Window { get; }
    internal PerformanceHost Diagnostics { get; }
    internal WindowHeader Header { get; }
    internal WindowCommands Commands { get; }
    internal ClientContext Context => Window.Context;
    internal DesktopActions Desktop { get; }
    internal AppSettings Settings => Context.Settings;
    internal RoomPicker Picker { get; }
    internal ChatPage Timeline { get; }
    internal RoomSession? Session => _connection.Session;
    internal CaptionManager Captions { get; }
    internal TranslationManager Translations { get; }
    internal bool Mini { get; private set; }
    internal string Presence { get; private set; } = "";
    internal bool CanGoBack => Page is Screen.Settings or Screen.Login
        || Page == Screen.Rooms && Session != null || Mini;
    IRoomPicker IRoomHost.Rooms => Picker;
    IRoomChat IRoomHost.Chat => Timeline;
    public SpeechController Speech => Captions.Speech;
    public Screen Page { get; private set; }
    public bool ClosingDown { get; private set; }
    public bool IsVisible => Window.IsVisible && Window.WindowState != WindowState.Minimized;
    public CancellationToken Lifetime { get; }

    internal async Task StartAsync()
    {
        Navigate(Screen.Rooms);
        if (Context.Demo)
        {
            await _connection.SelectAsync(SampleRoom.First);
            return;
        }
        if (Context.Store?.SettingsUnavailable == true)
        {
            Toast("无法读取设置，已暂停保存以保护原文件");
        }
        if (Context.Login is not { } login)
        {
            return;
        }

        AccountRestoration? restored = await login.RestoreAsync(() => Picker.Open(0, true));
        if (restored == null || ClosingDown || !ReferenceEquals(restored.Account, login.Current))
        {
            return;
        }
        if (restored.Account is { } account)
        {
            Settings.SwitchAccount(account.UserId);
            _connection.UpdatePresence();
            ScheduleSave();
        }
        if (Page == Screen.Rooms && !_connection.Selecting)
        {
            Picker.Open(0, true);
        }
        _preferences?.UpdateAccount();
        if (restored.Error is { } error)
        {
            Toast(error);
        }
    }

    public void Navigate(Screen destination) => Show(destination, false);

    internal void Show(Screen destination, bool mini)
    {
        if (ClosingDown)
        {
            return;
        }
        if (destination == Screen.Chat && Session == null)
        {
            destination = Screen.Rooms;
        }
        if (Page == Screen.Rooms)
        {
            _connection.CancelSelection();
            Picker.Leave();
        }
        if (Page == Screen.Login)
        {
            _login.Login.Stop();
        }
        if (destination == Screen.Settings && Page != Screen.Settings)
        {
            _settingsFrom = Page == Screen.Login ? _loginFrom : Page;
        }
        if (destination == Screen.Login && Page != Screen.Login)
        {
            _loginFrom = Page;
        }

        Screen previous = Page;
        Page = destination;
        Mini = mini && Page == Screen.Chat;
        if (Page != Screen.Chat)
        {
            Timeline.SetVisible(false);
        }

        Window.SetPage(destination switch
        {
            Screen.Chat => Timeline,
            Screen.Login => _login,
            Screen.Settings => _preferences ??= new SettingsPage(this),
            _ => Picker
        });
        if (Page == Screen.Rooms)
        {
            Picker.Open(Session?.Room.RoomId ?? 0, previous is Screen.Settings or Screen.Login);
        }
        if (Page == Screen.Settings)
        {
            _preferences?.Open();
        }
        if (Page == Screen.Login)
        {
            _ = _login.Login.StartAsync();
        }
        Header.SetRoom(Session?.Room);
        Header.Configure();
        ConfigureChat();
        UpdateVisibility();
        if (Mini)
        {
            Timeline.Compose();
        }
    }

    internal void Back()
    {
        if (Page == Screen.Settings)
        {
            Navigate(_settingsFrom);
        }
        else if (Page == Screen.Login)
        {
            Navigate(_loginFrom);
        }
        else if (Mini || Page == Screen.Rooms && Session != null)
        {
            Navigate(Screen.Chat);
        }
        else if (Page == Screen.Chat)
        {
            Navigate(Screen.Rooms);
        }
    }

    // 展开字幕历史时窗口会临时增高，仍按用户的聊天窗口高度判断紧凑布局。
    private bool UseCompact => Page == Screen.Chat && !Mini && (Window.Width < 280 || Settings.Height < 260);

    internal void Resized()
    {
        if (Page == Screen.Chat && _compact != UseCompact)
        {
            ConfigureChat();
        }
    }

    internal void ConfigureChat()
    {
        _compact = UseCompact;
        Timeline.Configure(_compact, Mini);
        Header.RefreshAvailability();
    }

    internal void UpdateVisibility()
    {
        if (!ClosingDown)
        {
            Timeline.SetVisible(IsVisible && Page == Screen.Chat);
        }
    }

    internal void ApplySettings()
    {
        if (ClosingDown)
        {
            return;
        }
        Window.ApplyAppearance();
        Header.Configure();
        HistoryLimits.Apply(Session?.Timeline ?? Timeline.Feed.Timeline, Settings);
        ConfigureChat();
        UpdatePreferences();
        _connection.UpdatePresence();
        Session?.SeedMissingStatistics();
        ScheduleSave();
    }

    internal void UpdatePreferences()
    {
        if (!ClosingDown && Page == Screen.Settings)
        {
            _preferences?.UpdateCommands();
        }
    }

    internal void ChangeMode()
    {
        Settings.SwitchPreset(Settings.AlternatePreset);
        ApplySettings();
        _preferences?.UpdateMode();
        Toast($"已切换到{Settings.CurrentPreset}模式");
    }

    public void UpdateHeader(Room? room) => Header.SetRoom(room);

    public void ShowConnection(string label, bool connected) => Header.SetStatus(label, connected);

    public void UpdateSpeech()
    {
        if (!ClosingDown)
        {
            Timeline.RefreshSpeech();
            Header.Refresh();
            _preferences?.UpdateSpeech();
        }
    }

    private void ShowPresence(string status)
    {
        Presence = status;
        _preferences?.UpdatePresence();
    }

    public void OpenLogin()
    {
        if (Context.Demo)
        {
            Toast("离线演示不会访问登录接口");
            return;
        }
        if (Timeline.Sending)
        {
            Toast("请等待本次发送完成");
            return;
        }
        Context.Login?.CancelRestore();
        Navigate(Screen.Login);
    }

    private void SignedIn(Account account, string session)
    {
        if (ClosingDown || Page != Screen.Login || Context.Login == null)
        {
            return;
        }

        string? warning = Context.Login.SignIn(account, session);
        if (Settings.Owner != 0 && Settings.Owner != account.UserId)
        {
            _connection.Forget();
        }
        Settings.SwitchAccount(account.UserId);
        Picker.Reset();
        Timeline.ResetRankings();
        _connection.Reconnect();
        Navigate(_loginFrom == Screen.Chat && Session != null ? Screen.Chat : Screen.Rooms);
        ScheduleSave();
        Toast(warning ?? "登录成功");
    }

    internal async Task AccountActionAsync()
    {
        if (Timeline.Sending)
        {
            Toast("请等待本次发送完成");
            return;
        }
        if (Context.Login?.Current is not { } account)
        {
            OpenLogin();
            return;
        }
        if (!await Sheet.Ask(Window, "退出登录", "将断开直播间连接，并清除保存在本机的登录状态。", "退出登录")
            || ClosingDown || !ReferenceEquals(Context.Login.Current, account))
        {
            return;
        }

        _connection.Forget();
        string? warning = Context.Login.SignOut();
        Settings.SwitchAccount(0);
        Picker.Reset();
        Timeline.ResetRankings();
        Navigate(Screen.Rooms);
        ScheduleSave();
        Toast(warning ?? "已退出登录");
    }

    public void SessionExpired()
    {
        if (ClosingDown || Context.Login?.Current == null)
        {
            return;
        }

        Speech.Stop();
        _connection.StopConnection();
        string? warning = Context.Login.SignOut();
        Timeline.ResetRankings();
        _connection.UpdatePresence();
        Picker.Reset();
        const string message = "登录已失效，请重新扫码";
        _connection.ShowDisconnected(message);
        if (Page == Screen.Rooms)
        {
            Picker.Open(Session?.Room.RoomId ?? 0);
            Picker.Error(message, true);
        }
        _preferences?.UpdateAccount();
        Toast(warning ?? message);
    }

    public void ConfirmSend(bool emoticon)
    {
        if (!emoticon && Page == Screen.Chat)
        {
            Timeline.Composer.Confirm();
        }
    }

    public void ScheduleSave() => Window.ScheduleSave();
    public void Toast(string message) => Window.Toast(message);

    internal void Close()
    {
        ClosingDown = true;
        Diagnostics.Dispose();
        Updates?.Dispose();
        Picker.Leave();
        _login.Login.Stop();
        _connection.CancelSelection();
        _connection.StopConnection();
        Captions.Close();
        Timeline.Close();
        Translations.Dispose();
    }
}
