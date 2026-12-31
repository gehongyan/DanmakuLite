using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using DanmakuLite.Effects;
using DanmakuLite.Interop;
using DanmakuLite.Models;
using DanmakuLite.Models.Layout;
using DanmakuLite.Models.Settings;
using DanmakuLite.Services.Accounts;
using DanmakuLite.Services.Captions;
using DanmakuLite.Services.Persistence;
using DanmakuLite.Services.Rooms;
using DanmakuLite.Shell;
using DanmakuLite.Themes;
using DanmakuLite.Translation;
using DanmakuLite.Views;
using DanmakuLite.Views.Captions;

namespace DanmakuLite;

/// <summary>协调房间会话、页面导航与桌面窗口的生命周期。</summary>
public partial class MainWindow
{
    private readonly LocalStore _store;
    private readonly AppSettings _settings;
    private readonly BilibiliClient _client = new();
    internal PerformanceHost Diagnostics { get; }
    internal RoomCoordinator RoomConnection { get; }
    private readonly CaptionSetup _captions;
    private readonly TranslationCoordinator _translations;
    internal SpeechController Speech => _captions.Speech;
    private readonly UpdateCoordinator _updates;
    private readonly ShortcutCoordinator _shortcuts;
    private readonly BackdropMonitor _backdrop;
    private readonly RoomMenu _roomMenu;
    private readonly RoomMenu _stripMenu;
    private readonly DispatcherTimer _noticeTimer = new() { Interval = TimeSpan.FromSeconds(3) };
    private readonly DispatcherTimer _saveTimer = new() { Interval = TimeSpan.FromMilliseconds(550) };
    private readonly DispatcherTimer _hoverTimer = new() { Interval = TimeSpan.FromMilliseconds(100) };
    private readonly CancellationTokenSource _lifetime = new();
    private DesktopIntegration? _desktop;
    private readonly AccountSession _accounts;
    private Screen _page;
    private Screen _loginFrom;
    private bool _compact;
    private bool _inputOnly;
    private readonly WindowSizing _sizing;
    internal Screen Page => _page;
    internal bool InputOnly => _inputOnly;
    internal RoomSession? Session => RoomConnection.Session;
    internal CancellationToken Lifetime => _lifetime.Token;
    internal bool ClosingDown => _exiting;
    internal bool BusyForUpdate => Chat.Sending || Speech.Installing || _captions.Preparing;
    internal bool SettingsFromStrip => _sizing.FromStrip;
    private bool _loginFromStrip;
    private bool _hotKeyActive;
    private bool _exiting;

    /// <summary>从本地存储加载设置并创建主窗口。</summary>
    public MainWindow() : this(new LocalStore())
    {
    }

    internal MainWindow(LocalStore store, IRoomStream? stream = null)
    {
        _store = store;
        _settings = _store.ReadSettings(SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight);
        _sizing = new WindowSizing(this, _settings);
        _accounts = new AccountSession(_store, _client);
        _backdrop = new BackdropMonitor(this);
        _backdrop.Changed += ApplyAppearance;
        InitializeComponent();
        Diagnostics = new PerformanceHost(this, _store.DataFolder, _settings);
        HeaderActions.DiagnosticsRequested += OpenDiagnostics;
        _captions = new CaptionSetup(this, _settings, _client);
        _captions.PreparationChanged += UpdateSpeech;
        _translations = new TranslationCoordinator(this, _store, Speech);
        _translations.Changed += UpdateSpeech;
        _updates = new UpdateCoordinator(this, _settings);
        _shortcuts = new ShortcutCoordinator(this, _settings, _captions, _updates);
        stream ??= new BilibiliRoomStream(_client);
        DanmakuLimitMonitor limits = new(stream.GetComposerProfileAsync, Chat.Composer.SetLengthLimit);
        Chat.Composer.LimitRequested += limits.Request;
        PresenceMonitor presence = new(
            (room, user, status, ct) => _client.MaintainPresenceWithProfileAsync(
                room, user, status, limits.ObservePresence(ct), ct),
            Settings.ShowPresence,
            Settings.ShowEntrance);
        RoomConnection = new RoomCoordinator(
            new WpfRoomHost(this),
            _settings,
            _accounts,
            stream,
            presence,
            limits);

        _roomMenu = CreateRoomMenu();
        _stripMenu = CreateRoomMenu(() => Navigate(Screen.Chat));
        RoomButton.ContextMenu = _roomMenu;
        AvatarButton.Click += (_, _) => _roomMenu.OpenRoom();
        StripHandle.ContextMenu = _stripMenu;

        BindWindow();
        BindRoomActions();
        BindWorkspace();
        BindSettings();
        ApplySettings();
        _translations.Configure();
    }

    private RoomMenu CreateRoomMenu(Action? restore = null)
    {
        long? CurrentRoom() => _page == Screen.Chat && !_exiting ? Session?.Room.RoomId : null;
        RoomMenu menu = new(CurrentRoom, OpenUrl, CopyText, restore);
        MenuItem settings = new() { Header = "设置", Icon = "\uE713" };
        settings.Click += (_, _) => Navigate(Screen.Settings);
        menu.Items.Add(settings);
        MenuItem diagnostics = new() { Header = "性能与诊断", Icon = "\uE9D9" };
        diagnostics.Click += (_, _) => OpenDiagnostics();
        menu.Items.Add(diagnostics);
        return menu;
    }

    internal void OpenDiagnostics()
    {
        if (_exiting)
        {
            return;
        }
        if (_page == Screen.Settings)
        {
            Back();
        }
        Diagnostics.Open();
    }

    private void BindWindow()
    {
        StateChanged += (_, _) => Diagnostics.VisibilityChanged();
        IsVisibleChanged += (_, _) =>
        {
            Diagnostics.VisibilityChanged();
            UpdateSampling();
            UpdateHoverFrame();
        };
        MouseEnter += (_, _) => UpdateHoverFrame();
        MouseLeave += (_, _) => UpdateHoverFrame();
        _hoverTimer.Tick += (_, _) => UpdateHoverFrame();
        _noticeTimer.Tick += (_, _) => Dismiss();
        _saveTimer.Tick += (_, _) => Save();
        if (_settings.Left is { } left && _settings.Top is { } top)
        {
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = left;
            Top = top;
        }
    }

    private void BindRoomActions()
    {
        Rooms.Selected += async id => await RoomConnection.SelectAsync(id);
        Rooms.RequestLogin += OpenLogin;
        Rooms.SessionExpired += SessionExpired;
        Rooms.FavoritesChanged += ScheduleSave;
        Chat.SendRequested += async emoticon => await RoomConnection.SendAsync(emoticon);
        Chat.RetryRequested += RoomConnection.Reconnect;
        Chat.LoginRequested += OpenLogin;
        Chat.IncomingTranslationFailed += Toast;
        Chat.PinFailed += Toast;
        Chat.Composer.EmojiPanel.LoadItems = _client.GetEmoticonsAsync;
        Chat.Composer.EmojiPanel.SessionExpired += SessionExpired;
        Login.Confirmed += SignedIn;
        Chat.Workspace.Actions.OpenRequested += OpenUrl;
        Chat.Workspace.Actions.CopyRequested += CopyText;
    }

    private void BindWorkspace()
    {
        Chat.RankSource = _client;
        Chat.SubscriptionsEdited += SavePresetChange;
        Chat.Workspace.Commands.Notice += Toast;
        Captions.ContextMenu = new ContextMenu();
        Captions.ContextMenuOpening += (_, _) =>
            Chat.Workspace.Commands.PopulateTool(FeedGroup.Captions, Captions.ContextMenu);
        Chat.Workspace.PanelsChanged += PanelsChanged;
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
            if (_page == Screen.Settings)
            {
                Settings.OnlyUnread.IsChecked = onlyUnread;
            }

            _shortcuts.Refresh();
            ScheduleSave();
        };
        Speech.Changed += UpdateSpeech;
        Captions.HeightRequested += height =>
        {
            _settings.CaptionHistoryHeight = height;
            UpdateSpeech();
            if (height > 0)
            {
                _settings.CaptionHistoryHeight = Captions.CaptionRows.Height;
            }
            ScheduleSave();
        };
        Captions.LayoutRequested += () =>
        {
            UpdateSpeech();
            if (Captions.Expanded)
            {
                Dispatcher.InvokeAsync(() => _desktop?.KeepOnScreen(), DispatcherPriority.Loaded);
            }
        };
    }

    private void PanelsChanged()
    {
        // 等待分栏的 SizeChanged 返回，再切换字幕条与独立字幕面板。
        Dispatcher.InvokeAsync(() =>
        {
            if (_exiting || _page != Screen.Chat)
            {
                return;
            }

            _shortcuts.Arrange();
            UpdateSpeech();
        }, DispatcherPriority.Loaded);
    }

    private void BindSettings()
    {
        Settings.AccountRequested += AccountAction;
        Settings.Changed += ApplySettings;
        Settings.DiagnosticsRequested += OpenDiagnostics;
        // 分类页总是单栏，换模式或重置后直接展示工作台。
        Settings.WorkspaceRequested += () => Chat.Tabs.SelectAll();
        Deactivated += (_, _) => Settings.CancelRecording();
        Settings.RegisterKey += key =>
        {
            if (_desktop?.TrySetHotKey(key) != true)
            {
                return false;
            }

            _hotKeyActive = true;
            return true;
        };
        Settings.ResetRequested += ResetBounds;
        Settings.ExitRequested += Exit;
        Settings.RepositoryRequested += OpenUrl;
        Settings.LicensesRequested += () => new LicensesWindow { Owner = this }.ShowDialog();
    }

    private async void WindowLoaded(object sender, RoutedEventArgs e)
    {
        if (_desktop != null)
        {
            return;
        }

        _desktop = new DesktopIntegration(this, ToggleFromDesktop, RestoreWindow,
            () =>
            {
                RestoreWindow();
                Navigate(Screen.Rooms);
            },
            () =>
            {
                RestoreWindow();
                Navigate(Screen.Settings);
            }, Exit);
        _desktop.SystemSettingsChanged += RefreshSystemTheme;
        _desktop.ResizeEdgeHovered += UpdateHoverFrame;
        _desktop.Sizing += Chat.MessageViewport.BeginResize;
        _desktop.SizingCompleted += Chat.MessageViewport.FinishResize;
        Chat.MessageViewport.ResizeStarted += UpdateHoverFrame;
        _desktop.SizingCompleted += UpdateHoverFrame;
        UpdateHoverFrame();
        _hotKeyActive = _desktop.TrySetHotKey(_settings.HotKey);
        if (_settings.Version == 0)
        {
            ScheduleSave();
        }

        Navigate(Screen.Rooms);
        if (!_hotKeyActive)
        {
            Toast("老板键不可用，请在设置中重新录制");
        }

        _updates.Start();
        await RestoreSessionAsync();
    }

    private async Task RestoreSessionAsync()
    {
        AccountRestoration? restored = await _accounts.RestoreAsync(() =>
        {
            if (_page == Screen.Rooms)
            {
                Rooms.Open(_client, _settings, null, 0, true);
            }
        });
        if (restored == null || _exiting || !ReferenceEquals(restored.Account, _accounts.Current))
        {
            return;
        }

        if (restored.Account is { } account)
        {
            _settings.SwitchAccount(account.UserId);
            RoomConnection.UpdatePresence();
        }
        if (_page == Screen.Rooms && !RoomConnection.Selecting)
        {
            Rooms.Open(_client, _settings, restored.Account, 0, false, keepQuery: true);
        }
        if (_page == Screen.Settings)
        {
            Settings.Open(_settings, restored.Account, _hotKeyActive);
        }

        if (restored.Error is { } error)
        {
            Toast(error);
        }
    }

    internal void SignedIn(Account account, string session)
    {
        string? warning = _accounts.SignIn(account, session);
        Chat.Composer.ClosePicker();
        if (_settings.Owner != 0 && _settings.Owner != account.UserId)
        {
            RoomConnection.Forget();
        }

        _settings.SwitchAccount(account.UserId);
        Rooms.Reset();
        Chat.ResetRankings();
        RoomConnection.Reconnect();
        Navigate(_loginFrom == Screen.Chat && Session != null ? Screen.Chat : Screen.Rooms, _loginFromStrip);
        ScheduleSave();
        Toast(warning ?? "登录成功");
    }

    internal void SessionExpired()
    {
        Speech.Stop();
        if (_accounts.Current == null)
        {
            return;
        }

        RoomConnection.StopConnection();
        string? warning = _accounts.SignOut();
        Chat.ResetRankings();
        RoomConnection.UpdatePresence();
        Rooms.Reset();
        if (warning != null)
        {
            Toast(warning);
        }

        const string hint = "登录已失效，请重新扫码";
        RoomConnection.ShowDisconnected(hint);
        if (_page == Screen.Rooms)
        {
            Rooms.Open(_client, _settings, null, Session?.Room.RoomId ?? 0, false);
            Rooms.Error(hint);
        }
        else if (_page == Screen.Settings)
        {
            Settings.Open(_settings, null, _hotKeyActive);
        }
    }

    private void AccountAction()
    {
        if (Chat.Sending)
        {
            Toast("请等待本次发送完成");
            return;
        }
        if (_accounts.Current == null)
        {
            OpenLogin();
            return;
        }
        RoomConnection.Forget();
        string? warning = _accounts.SignOut();
        _settings.SwitchAccount(0);
        Rooms.Reset();
        Save();
        Navigate(Screen.Rooms);
        if (warning == null)
        {
            Toast("已退出登录");
        }
        else
        {
            Rooms.Error(warning);
        }
    }

    internal void UpdateSpeech()
    {
        if (_exiting)
        {
            return;
        }

        if (_page == Screen.Settings)
        {
            Settings.ShowSpeech(Speech, Session?.Room.IsLive == true);
        }

        string label = _captions.Preparing ? "取消安装 FFmpeg"
            : Session == null ? "字幕设置" : Speech.Listening ? "关闭字幕"
            : !Speech.Installed ? "安装字幕模型" : "开启字幕";
        _shortcuts.UpdateCaptions(label);
        CaptionPane? pane = _page == Screen.Chat && !_inputOnly ? Chat.Workspace.Captions : null;
        pane?.Display(Speech, label, _translations.Profile.Captions.Mode);
        CaptionLayout layout = new(_inputOnly, _compact, pane == null && Speech.Listening,
            pane == null && Speech.StreamError, Chat.ExtraRowsHeight);
        bool visible = _page == Screen.Chat && layout.Visible;
        if (_inputOnly && Captions.Visibility == Visibility.Visible && !visible && Speech.StreamError)
        {
            Toast(Speech.Error ?? "语音转写已停止");
        }

        Captions.Prepare(Speech, visible);
        if (_page == Screen.Chat && !_inputOnly)
        {
            _sizing.ResizeForCaptions(layout.MinimumHeight(Captions.Expanded));
        }

        bool google = Captions.ShowGoogleCredit(_translations.Profile.Captions.Mode);
        GoogleBadge.Visibility = VisibleWhen(google
            || _page == Screen.Chat && !_inputOnly && _translations.Profile.Incoming.Mode == TranslationMode.Google);
        Chat.Margin = google && _inputOnly && !Captions.Expanded ? new Thickness(0, -6, 0, -6) : default;
        double listHeight = 0;
        if (_inputOnly)
        {
            if (_desktop != null)
            {
                _desktop.HorizontalResizeOnly = !Captions.Expanded;
            }
            double fixedHeight = Captions.Expanded ? layout.ExpandedBase(google) : layout.StripHeight;
            listHeight = _sizing.ResizeStrip(fixedHeight, Captions.Expanded);
        }
        else if (Captions.Expanded)
        {
            listHeight = layout.ListHeight(Height, GoogleBadge.Visibility == Visibility.Visible,
                Chat.Alert.Visibility == Visibility.Visible, _settings.CaptionHistoryHeight);
        }

        Captions.Display(layout, _translations.Profile.Captions, Width, listHeight);
    }

    internal void ConfirmSend(bool emoticon)
    {
        if (_inputOnly && IsVisible)
        {
            Dismiss();
            Chat.Composer.ShowSendConfirmation(true);
            _noticeTimer.Start();
        }
        else
        {
            Toast(emoticon ? "表情已提交" : "弹幕已提交");
        }
    }

    internal void OpenLogin()
    {
        if (Chat.Sending)
        {
            Toast("请等待本次发送完成");
            return;
        }
        _loginFrom = _page;
        _loginFromStrip = _inputOnly;
        Navigate(Screen.Login);
    }

    internal void Navigate(Screen destination, bool inputOnly = false)
    {
        if (_page == Screen.Login)
        {
            Login.Stop();
        }

        if (_page == Screen.Rooms && destination != Screen.Rooms)
        {
            Rooms.StopLoading();
            RoomConnection.CancelSelection();
        }
        if (destination == Screen.Chat && Session == null)
        {
            destination = Screen.Rooms;
        }

        bool pageChanged = _page != destination;
        bool enteringSettings = destination == Screen.Settings && _sizing.CaptureForSettings(_inputOnly);
        // 从设置进入扫码页再返回时，继续使用第一次进入设置前的小窗位置和迷你模式。
        bool temporary = _sizing.IsTemporary(destination);
        Dismiss();
        _page = destination;
        ApplyAppearance();
        bool chat = _page == Screen.Chat;
        if (_inputOnly != (chat && inputOnly))
        {
            Captions.Collapse();
        }

        _inputOnly = chat && inputOnly;
        if (pageChanged || !temporary)
        {
            _sizing.SizeForPage(_page, _inputOnly);
        }

        UpdatePageVisibility(chat);
        UpdateLayoutMode();
        if (!temporary && _sizing.HasOrigin)
        {
            _sizing.RestoreOrigin();
        }

        OpenPage(enteringSettings);
        Dispatcher.InvokeAsync(() => _desktop?.KeepOnScreen(), DispatcherPriority.Loaded);
    }

    private void UpdatePageVisibility(bool chat)
    {
        Header.Visibility = VisibleWhen(!_inputOnly);
        StripHandle.Visibility = VisibleWhen(_inputOnly);
        Chat.Composer.Input.ToolTip = _inputOnly ? $"发送到 {Session?.Room.Name} · Esc 还原窗口" : null;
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
            Screen.Rooms when Session == null => "浮幕 · 选择直播间",
            _ => "选择直播间"
        };
        if (_desktop != null)
        {
            _desktop.ResizeEnabled = chat || _page == Screen.Settings;
            _desktop.HorizontalResizeOnly = _inputOnly;
        }
    }

    private void OpenPage(bool enteringSettings)
    {
        switch (_page)
        {
            case Screen.Rooms:
                Rooms.Open(_client, _settings, _accounts.Current, Session?.Room.RoomId ?? 0, _accounts.Restoring);
                break;
            case Screen.Login:
                if (IsVisible)
                {
                    Login.Start();
                }

                break;
            case Screen.Settings:
                Settings.Open(_settings, _accounts.Current, _hotKeyActive);
                if (enteringSettings)
                {
                    Settings.ScrollToTop();
                }

                RoomConnection.UpdatePresence();
                Settings.ShowSpeech(Speech, Session?.Room.IsLive == true);
                break;
            case Screen.Chat:
                Chat.Focus();
                if (_inputOnly)
                {
                    Chat.Compose();
                }

                break;
        }
    }

    private static Visibility VisibleWhen(bool condition) => condition ? Visibility.Visible : Visibility.Collapsed;

    private bool UseCompactLayout => _page == Screen.Chat && !_inputOnly && (Width < 280 || _settings.Height < 260);

    private void UpdateLayoutMode()
    {
        bool chat = _page == Screen.Chat;
        bool back = _page != Screen.Rooms || Session != null;
        // 字幕临时拉高小窗时，不切换标题、分类和字体，避免整屏弹幕重新换行。
        _compact = UseCompactLayout;
        Chat.Configure(_settings, _compact, _inputOnly);
        UpdateSpeech();
        SectionTitle.Visibility = VisibleWhen(!chat);
        Mark.Visibility = VisibleWhen(!back);
        BackButton.Visibility = VisibleWhen(!chat && back);
        RoomButton.Visibility = Grip.Visibility = VisibleWhen(chat && !_inputOnly);
        RoomStatus.Visibility = VisibleWhen(chat && !_compact);
        _shortcuts.Refresh();
        Header.MinHeight = _compact ? 38 : chat ? 55 : 49;
        Header.BorderThickness = new Thickness(0, 0, 0, chat && !_compact ? 0 : 1);
        Avatar.Height = Avatar.Width = _compact ? 23 : 34;
        RoomName.FontSize = _compact ? 13 : 15;
        UpdateHeaderWidth();
    }

    private void UpdateHeaderWidth()
    {
        bool avatar = _page == Screen.Chat && !_inputOnly && Width >= (_compact ? 260 : 290);
        AvatarButton.Visibility = VisibleWhen(avatar);
        Number.Visibility = VisibleWhen(Width >= 336);
    }

    private void UpdateSampling() =>
        _backdrop.SetActive(!_exiting && IsVisible && _settings.Theme == WindowTheme.FollowBackground);

    private void RefreshSystemTheme()
    {
        if (!_exiting && _settings.Theme == WindowTheme.FollowSystem)
        {
            ApplyAppearance();
        }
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
        ThemeColors colors = light ? _settings.LightColors : _settings.DarkColors;
        ThemePalette.Apply(this, light, colors);
        if (Diagnostics.Window is { } monitor)
        {
            ThemePalette.ApplyFromOwner(monitor);
        }
        ThemePalette.Apply(_roomMenu, light, colors);
        ThemePalette.Apply(_stripMenu, light, colors);
        ThemePalette.Apply(HeaderActions.Menu, light, colors);
        ThemePalette.Apply(Chat.Composer.EditMenu, light, colors);
        Settings.SetLightTheme(light);
        bool content = _page is Screen.Rooms or Screen.Chat;
        // 设置与登录保留独立衬底，确保全透明状态下能看清开关和扫码提示。
        int opacity = content ? _settings.Opacity : Math.Max(85, _settings.Opacity);
        Color color = ThemePalette.Background(light, colors);
        color.A = (byte)(opacity * 255 / 100);
        SolidColorBrush background = new(color);
        Frame.Background = background;
        Frame.Visibility = VisibleWhen(opacity > 0);
        HitArea.Visibility = VisibleWhen(opacity == 0);
        double foregroundOpacity = content ? _settings.ForegroundOpacity / 100d : 1;
        bool highContrast = content && _settings.HighContrast;
        TextContrastEffect.Apply(ForegroundLayer, highContrast, foregroundOpacity, light);
        Chat.Composer.EmojiPanel.ApplyAppearance(light, background, foregroundOpacity, highContrast, colors);
        Chat.Workspace.ApplyAppearance(light, background, foregroundOpacity, highContrast, colors);
        if (Captions.IsVisible)
        {
            UpdateSpeech();
        }
    }

    private void UpdateHoverFrame()
    {
        // 缩放边缘收不到 WPF 的鼠标事件，只在指针经过这些区域时补查位置。
        bool visible = !_exiting && IsVisible && IsLoaded && WindowState != WindowState.Minimized;
        bool overGap = visible && !IsMouseOver && _desktop?.IsPointerInside() == true;
        _hoverTimer.IsEnabled = overGap;
        HoverFrame.Visibility = VisibleWhen(visible && (IsMouseOver || overGap));

        bool corner = overGap && _desktop?.LastResizeEdge == WindowHit.BottomRight;
        double scale = _desktop?.IsSizing == true ? 0.9 : corner ? 1.1 : 1;
        if (Motion.GetFeedbackScale(Grip) != scale)
        {
            Grip.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, scale == 1 ? "Handle" : "AccentLine");
            Motion.SetFeedbackScale(Grip, scale);
        }
    }

    internal void ApplySettings()
    {
        Motion.SetMode(this, _settings.AnimationMode);
        Topmost = _settings.OnTop;
        _shortcuts.Refresh();
        UpdateSampling();
        ApplyAppearance();
        HistoryLimits.Apply(Session?.Timeline ?? Chat.Counters.Timeline, _settings);
        Chat.Configure(_settings, _compact, _inputOnly);
        RoomConnection.UpdatePresence();
        Session?.SeedMissingStatistics();
        if (IsLoaded)
        {
            ScheduleSave();
        }
    }

    private void SavePresetChange()
    {
        HistoryLimits.Apply(Session?.Timeline ?? Chat.Counters.Timeline, _settings);
        if (_page == Screen.Settings)
        {
            Settings.LoadPreset(_settings);
        }

        _shortcuts.Refresh();
        ScheduleSave();
    }

    /// <inheritdoc/>
    protected override void OnStateChanged(EventArgs e)
    {
        if (WindowState == WindowState.Maximized)
        {
            WindowState = WindowState.Normal;
        }

        base.OnStateChanged(e);
    }

    private void WindowSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (_sizing.Adjusting || !IsLoaded || WindowState != WindowState.Normal)
        {
            return;
        }

        if (_page == Screen.Settings && e.WidthChanged)
        {
            _shortcuts.Arrange();
        }

        if (_page != Screen.Chat || _sizing.HasOrigin)
        {
            return;
        }

        if (_inputOnly)
        {
            bool userResize = _desktop?.IsSizing == true;
            bool historyChanged = e.HeightChanged && _sizing.ResizeMiniHistory(e.NewSize.Height, userResize);
            if (e.WidthChanged || historyChanged)
            {
                UpdateSpeech();
            }
            if (historyChanged && userResize)
            {
                ScheduleSave();
            }

            return;
        }
        // 系统工作区限制、切换 DPI 和展开字幕也会触发 SizeChanged，只有手动缩放才保存窗口大小。
        bool resizing = _desktop?.IsSizing == true;
        if (resizing)
        {
            _sizing.RememberResize(
                e.WidthChanged ? e.NewSize.Width : null,
                e.HeightChanged ? e.NewSize.Height : null);
        }

        if (UseCompactLayout != _compact)
        {
            UpdateLayoutMode();
        }
        else
        {
            if (e.WidthChanged)
            {
                UpdateHeaderWidth();
                _shortcuts.Arrange();
            }

            if (Captions.IsVisible && (e.WidthChanged || Captions.Expanded))
            {
                UpdateSpeech();
            }
        }

        if (resizing)
        {
            ScheduleSave();
        }
    }

    private void WindowMoved(object? sender, EventArgs e)
    {
        if (_desktop == null || !IsVisible || WindowState != WindowState.Normal || _exiting
            || _sizing.Adjusting || _sizing.HasOrigin)
        {
            return;
        }

        _settings.Left = Left;
        _settings.Top = Top;
        ScheduleSave();
    }

    private void ResetBounds()
    {
        _sizing.Reset();
        Navigate(Session == null ? Screen.Rooms : Screen.Chat);
        SettingsWindowPlacement.Center(this, new Size(Width, Height));
        _settings.Left = Left;
        _settings.Top = Top;
        ScheduleSave();
    }

    private void DragWindow(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount != 1 || e.LeftButton != MouseButtonState.Pressed || Mouse.Captured != null
            || !WindowDrag.CanStart(this, e.OriginalSource as DependencyObject))
        {
            return;
        }
        // 在 ListBoxItem 捕获鼠标之前交给系统移动，滚轮和滚动条仍由列表处理。
        e.Handled = true;
        if (!StripHandle.IsMouseOver)
        {
            DragMove();
            return;
        }

        StripHandle.SetResourceReference(Border.BackgroundProperty, "PressedPanel");
        Motion.SetFeedbackScale(StripDots, 0.88);
        try
        {
            DragMove();
        }
        finally
        {
            StripHandle.ClearValue(Border.BackgroundProperty);
            Motion.SetFeedbackScale(StripDots, 1);
        }
    }

    private void StripHandleClick(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2)
        {
            Navigate(Screen.Chat);
        }
    }

    private void Back()
    {
        if (_page == Screen.Chat)
        {
            if (Chat.CloseComposer())
            {
                return;
            }

            if (Captions.Expanded)
            {
                Captions.ToggleList();
            }
            else if (_inputOnly)
            {
                Navigate(Screen.Chat);
            }

            return;
        }
        if (_page == Screen.Login)
        {
            Navigate(_loginFrom, _loginFromStrip);
        }
        else if (Session != null)
        {
            Navigate(Screen.Chat, _page == Screen.Settings && SettingsFromStrip);
        }
        else
        {
            Navigate(Screen.Rooms);
        }
    }

    private void OnWindowKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.OemComma && Keyboard.Modifiers == ModifierKeys.Control && !Settings.Recording)
        {
            e.Handled = true;
            _shortcuts.Execute(ToolbarAction.Settings);
        }
        else if (e.Key == Key.Escape)
        {
            if (!HeaderActions.Collapse())
            {
                Back();
            }
            e.Handled = true;
        }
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
        if (Settings.Recording)
        {
            Settings.CancelRecording();
        }
        else
        {
            ToggleWindow();
        }
    }

    internal void ToggleWindow()
    {
        if (IsVisible)
        {
            _roomMenu.IsOpen = _stripMenu.IsOpen = false;
            HeaderActions.PanelMenu.IsOpen = HeaderActions.Menu.IsOpen = false;
            OwnedDialogs.Close(this);
            Chat.Workspace.SetVisible(false);
            Dismiss();
            Login.Stop();
            Hide();
        }
        else
        {
            RestoreWindow();
        }
    }

    internal void RestoreWindow()
    {
        if (_exiting || Dispatcher.HasShutdownStarted)
        {
            return;
        }

        bool hidden = !IsVisible;
        if (hidden)
        {
            Show();
        }

        if (WindowState == WindowState.Minimized)
        {
            WindowState = WindowState.Normal;
        }

        RefreshSystemTheme();
        _desktop?.KeepOnScreen();
        Activate();
        OwnedDialogs.Activate(this);
        UpdateHoverFrame();
        if (hidden && _page == Screen.Login)
        {
            Login.Start();
        }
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
            using Process? browser = Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch (Exception error) when (error is Win32Exception or InvalidOperationException)
        {
            Toast($"无法打开默认浏览器，请手动访问 {url}");
        }
    }

    internal void Toast(string message)
    {
        if (!IsVisible || _exiting)
        {
            return;
        }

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

    internal void ScheduleSave()
    {
        _saveTimer.Stop();
        _saveTimer.Start();
    }

    private void Save()
    {
        _saveTimer.Stop();
        try
        {
            _store.SaveSettings(_settings);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Toast(_store.SettingsUnavailable
                ? "未能读取原设置，已暂停保存。请检查设置文件后重启浮幕"
                : "设置保存失败，请检查目录权限");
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
            if (IsVisible)
            {
                ToggleWindow();
            }

            return;
        }
        _exiting = true;
        _hoverTimer.Stop();
        _backdrop.SetActive(false);
        Chat.Workspace.CloseWindows();
        Chat.Workspace.Ranking?.Detach();
        Chat.Workspace.Members?.Detach();
        Chat.Composer.ClosePicker();
        _lifetime.Cancel();
        Diagnostics.Dispose();
        _updates.Dispose();
        Speech.CancelDownload();
        Speech.Stop();
        _translations.Dispose();
        RoomConnection.CancelSelection();
        _accounts.CancelRestore();
        RoomConnection.StopConnection();
        Rooms.Reset();
        Login.Stop();
        Save();
        _desktop?.Dispose();
        _client.Dispose();
        _lifetime.Dispose();
    }
}
