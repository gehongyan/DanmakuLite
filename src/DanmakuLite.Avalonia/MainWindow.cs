using Avalonia.Interactivity;
using Avalonia.Platform;
using DanmakuLite.Desktop.Shell;
using DanmakuLite.Services.Persistence;
using DanmakuLite.Themes;
using Path = Avalonia.Controls.Shapes.Path;

namespace DanmakuLite.Desktop;

internal sealed class MainWindow : Window
{
    private readonly Border _frame = new()
    {
        Classes = { "frame" },
        CornerRadius = new CornerRadius(16),
        BorderThickness = new Thickness(1),
        ClipToBounds = true
    };
    private readonly ContentControl _page = new()
    {
        HorizontalContentAlignment = HorizontalAlignment.Stretch,
        VerticalContentAlignment = VerticalAlignment.Stretch
    };
    private readonly ForegroundContrast _main;
    private readonly TextBlock _message = Ui.Text("", null, true);
    private readonly Border _toast;
    private readonly Border _miniBar;
    private readonly Path _grip = new()
    {
        Data = Geometry.Parse("M0,9 L9,0 M5,9 L9,5"),
        StrokeThickness = 1.2,
        Classes = { "resize" },
        HorizontalAlignment = HorizontalAlignment.Right,
        VerticalAlignment = VerticalAlignment.Bottom,
        Margin = new Thickness(0, 0, 5, 5),
        IsHitTestVisible = false
    };
    private readonly DispatcherTimer _save = new() { Interval = TimeSpan.FromMilliseconds(550) };
    private readonly DispatcherTimer _notice = new() { Interval = TimeSpan.FromSeconds(3.4) };
    private readonly WindowPlacement _placement;
    private readonly WindowWorkArea _workArea;
    private readonly BackdropMonitor _backdrop;
    private readonly bool _native;
    private DesktopBridge? _desktop;
    private bool _started;
    private bool _closing;
    private bool _dirty;

    internal ClientContext Context { get; }
    internal DesktopShell Shell { get; }
    internal bool HotKeyActive { get; private set; }
    private AppSettings Settings => Context.Settings;

    static MainWindow()
    {
        MinWidthProperty.OverrideDefaultValue<MainWindow>(240);
        MinHeightProperty.OverrideDefaultValue<MainWindow>(160);
        CanMaximizeProperty.OverrideDefaultValue<MainWindow>(false);
        TransparencyLevelHintProperty.OverrideDefaultValue<MainWindow>([WindowTransparencyLevel.Transparent]);
    }

    internal MainWindow(bool demo, bool play = true, LocalStore? store = null, bool native = true)
    {
        _native = native && !demo;
        Title = "浮幕";
        // 显式切换原生窗口装饰，并覆盖 Window 主题的 Surface 背景。
        WindowDecorations = WindowDecorations.None;
        Background = Brushes.Transparent;
        using Stream icon = AssetLoader.Open(new Uri("avares://DanmakuLite.Avalonia/Assets/Floating.ico"));
        Icon = new WindowIcon(icon);

        PixelRect work = Screens.Primary?.WorkingArea ?? new PixelRect(0, 0, 1440, 900);
        double scale = Screens.Primary?.Scaling ?? 1;
        Context = new ClientContext(demo, work.Width / scale, work.Height / scale, play, store);
        _placement = new WindowPlacement(this, Settings);
        _placement.Initialize();
        _workArea = new WindowWorkArea(this);
        _backdrop = new BackdropMonitor(this, _frame);
        _backdrop.Changed += ThemeChanged;
        Palette.SetTextRendering(this);
        ApplyTheme();
        Shell = new DesktopShell(this);
        Shell.Timeline.MiniLayoutChanged += layout =>
        {
            if (Shell.Mini)
            {
                _placement.SetMiniHistory(layout);
                _workArea.Check();
            }
        };
        Shell.Timeline.CaptionMinimumChanged += height =>
        {
            double previous = Height;
            _placement.SetCaptionMinimum(Shell.Page == Screen.Chat && !Shell.Mini ? height : 0);
            if (Height > previous)
            {
                _workArea.Check();
            }
        };
        _miniBar = CreateMiniHandle();
        Panel pages = new() { Children = { _page, _miniBar } };
        _main = new ForegroundContrast(Ui.Rows("Auto,*", Shell.Header, pages));
        _message.MaxLines = 4;
        _message.FontSize = 12;
        _toast = new Border
        {
            IsVisible = false,
            IsHitTestVisible = false,
            CornerRadius = new CornerRadius(12),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(11, 6),
            Margin = new Thickness(12, 0, 12, 57),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Bottom,
            Child = _message
        };
        _toast.Bind(Border.BackgroundProperty, _toast.GetResourceObservable("Panel"));
        _toast.Bind(Border.BorderBrushProperty, _toast.GetResourceObservable("AccentLine"));
        _frame.Child = new Panel { Children = { _main, _toast, _grip } };
        Content = _frame;
        ApplyAppearance();
        _save.Tick += (_, _) => Save();
        _notice.Tick += (_, _) =>
        {
            _notice.Stop();
            _toast.IsVisible = false;
        };
        // 只在窗口内容内接管拖动。菜单外的第一次按下要先交给框架的弹层关闭逻辑。
        _frame.AddHandler(PointerPressedEvent, WindowPressed, RoutingStrategies.Tunnel);
        _frame.AddHandler(PointerMovedEvent, ResizeHover, RoutingStrategies.Tunnel);
        PointerExited += (_, _) => ShowEdge(null);
        PointerReleased += (_, _) => _grip.Classes.Remove("sizing");
        SizeChanged += (_, e) =>
        {
            if (Shell.Mini && e.HeightChanged)
            {
                ResizeMiniHistory(e.NewSize.Height, _workArea.IsSizing);
            }
            SavePosition();
            Shell.Resized();
        };
        PositionChanged += (_, _) => SavePosition();
        PropertyChanged += (_, e) =>
        {
            if (_started && !_closing && (e.Property == IsVisibleProperty || e.Property == WindowStateProperty))
            {
                Shell.UpdateVisibility();
                Shell.Diagnostics.VisibilityChanged();
                UpdateBackdrop();
            }
        };
    }

    private Border CreateMiniHandle()
    {
        Border drag = Ui.Grip("移动窗口，右键打开直播间操作菜单，双击还原窗口", StandardCursorType.SizeAll);
        drag.Width = 16;
        drag.Height = 52;
        drag.HorizontalAlignment = HorizontalAlignment.Left;
        drag.CornerRadius = new CornerRadius(7);
        drag.Margin = new Thickness(5, 0, 0, 0);
        drag.VerticalAlignment = VerticalAlignment.Bottom;
        Ui.AttachMenu(drag, Shell.Header.RoomMenu);
        drag.PointerPressed += (_, args) =>
        {
            if (!args.GetCurrentPoint(drag).Properties.IsLeftButtonPressed)
            {
                return;
            }
            args.Handled = true;
            if (args.ClickCount == 2)
            {
                Shell.Back();
                return;
            }
            drag.Classes.Add("dragging");
            try
            {
                BeginMoveDrag(args);
            }
            finally
            {
                drag.Classes.Remove("dragging");
            }
        };
        return drag;
    }

    internal Task Ready { get; private set; } = Task.CompletedTask;

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        if (_started)
        {
            return;
        }
        _started = true;
        Motion.Configure(this, Settings.AnimationMode);
        if (_native && this.TryGetPlatformHandle() is { HandleDescriptor: "HWND", Handle: var hwnd } && hwnd != 0)
        {
            _desktop = new DesktopBridge(this, hwnd, RestoreWindow,
                () => Open(Screen.Rooms), () => Open(Screen.Settings), Close);
            Shell.EnableUpdates();
            _desktop.HotKeyPressed += ToggleWindow;
            _desktop.SystemChanged += () =>
            {
                Motion.Configure(this, Settings.AnimationMode);
                if (Settings.Theme == WindowTheme.FollowSystem)
                {
                    ThemeChanged();
                }
            };
            if (Settings.HotKey.Length > 0 && !TrySetHotKey(Settings.HotKey))
            {
                Toast("老板键被占用，请在设置中更换");
            }
        }
        Ready = Shell.StartAsync();
    }

    private void Open(Screen page)
    {
        RestoreWindow();
        if (IsEnabled)
        {
            Shell.Navigate(page);
        }
    }

    internal void SetPage(Control page)
    {
        ShowEdge(null);
        _notice.Stop();
        _toast.IsVisible = false;
        _placement.Arrange(Shell.Page, Shell.Mini);
        Shell.Header.IsVisible = !Shell.Mini;
        _miniBar.IsVisible = Shell.Mini;
        _grip.IsVisible = Shell.Page == Screen.Chat && !Shell.Mini;
        _toast.Margin = Shell.Mini ? new Thickness(6, 0) : new Thickness(12, 0, 12, 57);
        _toast.VerticalAlignment = Shell.Mini ? VerticalAlignment.Center : VerticalAlignment.Bottom;
        _page.Content = page;
        ApplyAppearance();
    }

    internal void ResetPlacement()
    {
        _placement.Reset();
        ScheduleSave();
    }

    internal bool TrySetHotKey(string gesture)
    {
        if (_desktop == null ? !Context.Demo && gesture.Length > 0 : !_desktop.TrySetHotKey(gesture))
        {
            return false;
        }
        HotKeyActive = !Context.Demo && gesture.Length > 0;
        Settings.HotKey = gesture;
        ScheduleSave();
        return true;
    }

    private void ApplyTheme()
    {
        bool light = Settings.Theme switch
        {
            WindowTheme.FollowSystem => WindowsTheme.ReadIsLight(),
            WindowTheme.FollowBackground => _backdrop.IsLight,
            _ => Settings.Theme == WindowTheme.Light
        };
        Palette.Apply(Application.Current!, Settings, light);
    }

    private void ThemeChanged()
    {
        ApplyAppearance();
        Shell.ConfigureChat();
    }

    internal void ApplyAppearance()
    {
        ApplyTheme();
        bool chat = Shell.Page == Screen.Chat;
        Motion.Configure(this, Settings.AnimationMode);
        int opacity = chat ? Settings.Opacity : Math.Max(85, Settings.Opacity);
        _frame.Background = Palette.Fade(Palette.Current.Surface, Math.Max(1, opacity * 255 / 100));
        _main.Apply(Settings, chat);
        ApplyTopmost();
        UpdateBackdrop();
    }

    internal void ApplyTopmost()
    {
        Topmost = Settings.OnTop;
        foreach (var panel in Shell.Timeline.Workspace.Windows)
        {
            panel.Topmost = Settings.OnTop;
        }
    }

    private void UpdateBackdrop() =>
        _backdrop.SetActive(_native && _started && !_closing && Shell.IsVisible
            && Settings.Theme == WindowTheme.FollowBackground);

    internal void ToggleWindow()
    {
        if (!IsVisible || WindowState == WindowState.Minimized)
        {
            RestoreWindow();
        }
        else if (_desktop != null)
        {
            Hide();
        }
        else
        {
            WindowState = WindowState.Minimized;
        }
    }

    internal void RestoreWindow()
    {
        if (_closing)
        {
            return;
        }
        if (!IsVisible)
        {
            Show();
        }
        if (WindowState == WindowState.Minimized)
        {
            WindowState = WindowState.Normal;
        }
        _workArea.Check();
        Activate();
    }

    internal void Toast(string text)
    {
        if (_closing)
        {
            return;
        }
        _message.Text = text;
        bool reveal = !_toast.IsVisible;
        _toast.IsVisible = true;
        if (reveal)
        {
            Motion.FadeIn(_toast);
        }
        _notice.Stop();
        _notice.Start();
    }

    internal void ResizeMiniHistory(double height, bool userResize)
    {
        if (!Shell.Mini || !Shell.Timeline.MiniHistory.Resize(height))
        {
            return;
        }
        if (userResize)
        {
            Settings.MiniCaptionHistoryHeight = Shell.Timeline.MiniHistory.HistoryHeight;
            ScheduleSave();
        }
        Shell.Timeline.RefreshSpeech();
    }

    internal WindowEdge? ResizeEdge(Point point)
    {
        if (!CanResize || WindowState != WindowState.Normal || Shell.Page is not (Screen.Chat or Screen.Settings))
        {
            return null;
        }
        return WindowGrip.Edge(point, Bounds.Size, Shell.Mini && !Shell.Timeline.MiniHistory.Expanded);
    }

    private void ShowEdge(WindowEdge? edge)
    {
        Cursor? cursor = WindowGrip.CursorFor(edge);
        if (!ReferenceEquals(_frame.Cursor, cursor))
        {
            _frame.Cursor = cursor;
        }
        _grip.Classes.Set("hover", edge == WindowEdge.SouthEast);
    }

    private void ResizeHover(object? sender, PointerEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            _grip.Classes.Remove("sizing");
            ShowEdge(ResizeEdge(e.GetPosition(this)));
        }
    }

    private void WindowPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.Pointer.IsPrimary ||
            e.GetCurrentPoint(this).Properties.PointerUpdateKind != PointerUpdateKind.LeftButtonPressed)
        {
            return;
        }
        if (ResizeEdge(e.GetPosition(this)) is { } edge)
        {
            e.Handled = true;
            _grip.Classes.Set("sizing", edge == WindowEdge.SouthEast);
            try
            {
                BeginResizeDrag(edge, e);
            }
            finally
            {
                _grip.Classes.Remove("sizing");
            }
            return;
        }

        // Avalonia 鼠标按下时会隐式捕获命中控件，在列表项处理按下前将移动交给系统。
        if (e.ClickCount == 1 && WindowDrag.CanStart(_frame, e.Source as Visual, e.Pointer.Type))
        {
            e.Handled = true;
            BeginMoveDrag(e);
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled)
        {
            return;
        }
        if (e.Key == Key.Escape && (Shell.Header.Strip.Collapse()
            || Shell.Page == Screen.Chat && Shell.Timeline.CollapseCaptionHistory()))
        {
            e.Handled = true;
        }
        else if (e.Key == Key.Escape && Shell.CanGoBack)
        {
            e.Handled = true;
            Shell.Back();
        }
        else if (e.Key == Key.OemComma && e.KeyModifiers == KeyModifiers.Control)
        {
            e.Handled = true;
            Shell.Navigate(Screen.Settings);
        }
    }

    private void SavePosition()
    {
        if (_started && !_closing && _placement.Record())
        {
            ScheduleSave();
        }
    }

    internal void ScheduleSave()
    {
        if (_closing || Context.Store is not { SettingsUnavailable: false })
        {
            return;
        }
        _dirty = true;
        _save.Stop();
        _save.Start();
    }

    private void Save()
    {
        _save.Stop();
        if (!_dirty || Context.Store is not { SettingsUnavailable: false } store)
        {
            return;
        }

        try
        {
            store.SaveSettings(Settings);
            _dirty = false;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Toast("未能写入设置，请检查本地存储");
        }
    }

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        base.OnClosing(e);
        if (!e.Cancel)
        {
            Shutdown();
        }
    }

    private void Shutdown()
    {
        if (_closing)
        {
            return;
        }

        SavePosition();
        _closing = true;
        _notice.Stop();
        _backdrop.SetActive(false);
        _desktop?.Dispose();
        Shell.Close();
        Save();
        Context.Dispose();
    }

    protected override void OnClosed(EventArgs e)
    {
        Shutdown();
        base.OnClosed(e);
    }
}
