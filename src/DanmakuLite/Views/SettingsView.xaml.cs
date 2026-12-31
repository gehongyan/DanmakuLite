using DanmakuLite.Bilibili.Audio;
using DanmakuLite.Effects;
using DanmakuLite.Interop;
using DanmakuLite.Models;
using DanmakuLite.Models.Settings;
using DanmakuLite.Services.Captions;
using DanmakuLite.Services.Ffmpeg;
using DanmakuLite.Speech;
using DanmakuLite.Translation;
using DanmakuLite.Updates;
using DanmakuLite.ViewModels.Settings;
using Microsoft.Win32;

namespace DanmakuLite.Views;

/// <summary>管理全局设置与当前模式的布局、事件和快捷操作。</summary>
public partial class SettingsView
{
    private readonly ImageCacheViewModel _imageCache;
    private AppSettings? _settings;
    private bool _keyReady;
    private bool _light;
    private int _ffmpegCheck;
    private string? _ffmpegProgress;
    internal bool Recording { get; private set; }
    /// <summary>用户修改设置时通知主窗口应用并保存。</summary>
    public event Action? Changed;
    internal event Action? WorkspaceRequested;
    internal event Action? DiagnosticsRequested;

    /// <summary>请求注册老板键，由宿主返回注册结果。</summary>
    public event Func<string, bool>? RegisterKey;
    /// <summary>用户请求登录或退出当前账号时触发。</summary>
    public event Action? AccountRequested;
    /// <summary>用户请求恢复默认窗口尺寸与位置时触发。</summary>
    public event Action? ResetRequested;
    /// <summary>用户选择退出应用时触发。</summary>
    public event Action? ExitRequested;
    /// <summary>用户请求切换实时字幕时触发。</summary>
    public event Action? SpeechRequested;
    internal event Action? FfmpegRequested;
    internal event Action? UpdateRequested;
    internal event Action<UpdateChannel>? ChannelRequested;
    internal event Action<UpdateSource>? SourceRequested;
    internal event Action? RetryRequested;
    internal event Action? RetryDismissed;
    internal event Action<string>? RepositoryRequested;
    internal event Action? LicensesRequested;
    internal event Action<TranslationArea>? TranslationRequested;
    internal event Action? ManualModelRequested;
    /// <summary>用户选择新的语音识别语言时触发。</summary>
    public event Action<SpeechLanguage>? LanguageChanged;

    /// <summary>创建设置页并连接各分区的编辑控件。</summary>
    public SettingsView() : this(new ImageCacheViewModel()) { }

    internal SettingsView(ImageCacheViewModel imageCache)
    {
        InitializeComponent();
        _imageCache = imageCache;
        HistoryChoice.ToolTip = HistoryLimits.Hint;
        _imageCache.Changed += ShowImageCache;
        ClearImageCache.ToolTip = ImageCacheViewModel.Help;
        ShowImageCache();
        PresetPanel.Changed += PresetChanged;
        Shortcuts.Changed += () => Changed?.Invoke();
        EventsPanel.Changed += () =>
        {
            if (_settings == null)
            {
                return;
            }

            UpdateUnreadOptions(_settings);
            Changed?.Invoke();
        };
        VersionLabel.Text = $"浮幕 v{AppVersion.Display}";
        ShowSource(UpdateSource.GitHub);
        RepositoryButton.ToolTip = AppVersion.RepositoryUrl;
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible)
            {
                _ = _imageCache.RefreshAsync();
            }
            else
            {
                CancelRecording();
            }
        };
    }

    private void ShowImageCache()
    {
        ImageCacheStatus.Text = _imageCache.Status;
        ClearImageCache.IsEnabled = !_imageCache.IsClearing;
    }

    private async void ClearImageCacheClick(object sender, RoutedEventArgs e) => await _imageCache.ClearAsync();

    internal void Open(AppSettings settings, Account? account, bool registered)
    {
        _settings = null;
        DisplayName.Text = account?.Name ?? "尚未登录";
        Face.NameText = account?.Name ?? "我";
        Face.Url = account?.Avatar;
        AccountAction.Content = account == null ? "扫码登录" : "退出登录";
        AutoUpdate.IsChecked = settings.CheckForUpdates;
        ShowSource(settings.UpdateSource);
        SelectLanguage(settings.SpeechLanguage);
        LoadShared(settings);
        LoadPreset(settings);
        UpdatePreview();
        CheckFfmpeg();
        _keyReady = registered;
        EndRecording();
    }

    private void ShowHistory(AppSettings settings)
    {
        int limit = settings.HistoryLimit;
        int minimum = settings.HistoryMinimum;
        HistoryValue.Text = HistoryLimits.Label(limit);
        MinimumValue.Text = HistoryLimits.Label(HistoryLimits.EffectiveMinimum(limit, minimum));
        MinimumChoice.ToolTip = HistoryLimits.MinimumHint(limit, minimum);
    }

    private void HistoryClick(object sender, RoutedEventArgs e)
    {
        if (_settings == null)
        {
            return;
        }

        bool reserve = sender == MinimumChoice;
        int selected = reserve ? _settings.HistoryMinimum : _settings.HistoryLimit;
        ContextMenu menu = new()
        {
            PlacementTarget = (Button)sender,
            Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom
        };
        menu.SetResourceReference(StyleProperty, "ActionMenu");
        foreach (int value in reserve ? HistoryLimits.Minimums : HistoryLimits.Choices)
        {
            MenuItem item = new()
            {
                Header = reserve
                    ? HistoryLimits.OptionLabel(_settings.HistoryLimit, value) : HistoryLimits.Label(value),
                Icon = selected == value ? "\uE73E" : null
            };
            item.Click += (_, _) =>
            {
                if (_settings == null || selected == value)
                {
                    return;
                }
                if (reserve)
                {
                    _settings.HistoryMinimum = value;
                }
                else
                {
                    _settings.HistoryLimit = value;
                }
                ShowHistory(_settings);
                Changed?.Invoke();
            };
            menu.Items.Add(item);
        }
        menu.IsOpen = true;
    }

    private void PresetChanged()
    {
        if (_settings == null)
        {
            return;
        }

        LoadPreset(_settings);
        Changed?.Invoke();
        WorkspaceRequested?.Invoke();
    }

    // 共用设置仅在打开设置页时读取。切换预设无需重置滑块，也不会触发 ValueChanged。
    private void LoadShared(AppSettings settings)
    {
        DarkMode.IsChecked = settings.Theme == WindowTheme.Dark;
        LightMode.IsChecked = settings.Theme == WindowTheme.Light;
        SystemMode.IsChecked = settings.Theme == WindowTheme.FollowSystem;
        BackgroundMode.IsChecked = settings.Theme == WindowTheme.FollowBackground;
        OpacitySlider.Value = settings.Opacity;
        ForegroundSlider.Value = settings.ForegroundOpacity;
        HighContrast.IsChecked = settings.HighContrast;
        AnimationOff.IsChecked = settings.AnimationMode == AnimationMode.Off;
        AnimationAuto.IsChecked = settings.AnimationMode == AnimationMode.Automatic;
        AnimationAlways.IsChecked = settings.AnimationMode == AnimationMode.Always;
        ShowHistory(settings);
        FontSlider.Value = settings.FontSize;
        OnTop.IsChecked = settings.OnTop;
    }

    internal void LoadPreset(AppSettings settings)
    {
        _settings = null;
        PresetPanel.Open(settings);
        OnlyUnread.IsChecked = settings.OnlyUnread;
        KeepImportantUnread.IsChecked = settings.KeepImportantUnread;
        ShowTime.IsChecked = settings.ShowTime;
        ShowNickname.IsChecked = settings.ShowNickname;
        ShowRoomAdmin.IsChecked = settings.ShowRoomAdmin;
        ShowUserTitle.IsChecked = settings.ShowUserTitle;
        ShowChatBubble.IsChecked = settings.ShowChatBubble;
        ShowWealthLevel.IsChecked = settings.ShowWealthLevel;
        ShowMedals.IsChecked = settings.ShowMedals;
        ShowMedalLevel.IsChecked = settings.ShowMedalLevel;
        ShowGuardIcon.IsChecked = settings.ShowGuardIcon;
        ShowEmoticons.IsChecked = settings.ShowEmoticons;
        ShowGiftIcon.IsChecked = settings.ShowGiftIcon;
        ShowGiftCount.IsChecked = settings.ShowGiftCount;
        ShowGiftPrice.IsChecked = settings.ShowGiftPrice;
        ShowBlindBox.IsChecked = settings.ShowBlindBox;
        ShowSuperChatLabel.IsChecked = settings.ShowSuperChatLabel;
        ShowSuperChatPrice.IsChecked = settings.ShowSuperChatPrice;
        MaintainPresence.IsChecked = settings.MaintainPresence;
        ShowComposer.IsChecked = settings.ShowComposer;
        ComposerMedal.IsChecked = settings.Composer.Medal;
        ComposerCounter.IsChecked = settings.Composer.Counter;
        ComposerTranslation.IsChecked = settings.Composer.Translation;
        ComposerStyle.IsChecked = settings.Composer.Style;
        ComposerEmoji.IsChecked = settings.Composer.Emoji;
        ComposerLike.IsChecked = settings.Composer.Like;
        ShowMessagePins.IsChecked = settings.ShowMessagePins;
        SingleColumn.IsChecked = settings.ChatLayout.Columns == 1;
        SplitColumns.IsChecked = settings.ChatLayout.Columns > 1;
        Shortcuts.Open(settings);
        EventsPanel.Open(settings);
        UpdateUnreadOptions(settings);
        _settings = settings;
    }

    private void UpdateUnreadOptions(AppSettings settings) =>
        UnreadOptions.Visibility = settings.CanFilterUnread ? Visibility.Visible : Visibility.Collapsed;

    internal void ScrollToTop()
    {
        SettingsScroll.ScrollToTop();
        DetailsScroll.ScrollToTop();
    }

    private void HistoryFieldsSizeChanged(object sender, SizeChangedEventArgs e) =>
        HistoryFields.Columns = e.NewSize.Width < 316 ? 1 : 2;

    private void SettingsSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (!e.WidthChanged || e.NewSize.Width <= 0)
        {
            return;
        }

        double width = e.NewSize.Width;
        ThemeChoices.Columns = width < 290 ? 2 : 4;
        Languages.Columns = width < 300 ? 3 : 6;
        Languages.Rows = width < 300 ? 2 : 1;
        MessageDisplayOptions.Columns = width < 310 ? 1 : 2;
        ComposerOptionsGrid.Columns = MessageDisplayOptions.Columns;
        Grid.SetRow(AutoUpdate, width < 340 ? 1 : 0);
        Grid.SetColumn(AutoUpdate, width < 340 ? 0 : 2);
        Grid.SetColumnSpan(AutoUpdate, width < 340 ? 3 : 1);

        bool wide = width >= 680;
        if (wide == (DetailsScroll.Content != null))
        {
            return;
        }

        // 窄屏只保留一个滚动容器。复用同一组控件，保留展开状态和当前选择。
        if (wide)
        {
            Primary.Children.Remove(Details);
            Details.Margin = new Thickness(18, 12, 18, 14);
            DetailsScroll.Content = Details;
        }
        else
        {
            DetailsScroll.Content = null;
            Details.Margin = new Thickness(0, 14, 0, 0);
            Primary.Children.Insert(Primary.Children.IndexOf(BossKeyRow), Details);
        }
        DetailsColumn.Width = wide ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
        DetailsScroll.Visibility = Divider.Visibility = wide ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ChangeKey(object sender, RoutedEventArgs e)
    {
        if (_settings == null)
        {
            return;
        }

        if (Recording)
        {
            EndRecording();
            return;
        }
        KeyChoice.Focus();
        Recording = true;
        KeyChoice.Content = "请按快捷键…";
        ShowHint("按组合键或功能键，Esc 取消，Delete 清除");
        KeyChoice.BringIntoView();
    }

    private void CaptureKey(object sender, KeyEventArgs e)
    {
        if (!Recording)
        {
            return;
        }

        e.Handled = true;
        if (e.IsRepeat)
        {
            return;
        }

        RecordKey(e.Key == Key.System ? e.SystemKey : e.Key, Keyboard.Modifiers);
    }

    internal void RecordKey(Key key, ModifierKeys modifiers)
    {
        if (!Recording)
        {
            return;
        }

        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift
            or Key.LWin or Key.RWin)
        {
            return;
        }

        if (key == Key.Escape)
        {
            EndRecording();
            return;
        }
        if (modifiers == ModifierKeys.None && key is Key.Delete or Key.Back)
        {
            SetKey("");
            return;
        }
        if (!HotKeyGesture.TryCreate(key, modifiers, out HotKeyGesture gesture))
        {
            ShowHint("请使用 Ctrl 或 Alt 组合键，或功能键（F12 除外）");
            return;
        }
        SetKey(gesture.ToString());
    }

    private void SetKey(string next)
    {
        if (_settings == null)
        {
            return;
        }

        if (RegisterKey?.Invoke(next) != true)
        {
            ShowHint(next.Length == 0 ? "清除失败，原快捷键已保留" : "组合已被占用或不可用，请换一组，Esc 取消");
            return;
        }
        _keyReady = true;
        _settings.HotKey = next;
        EndRecording();
        Changed?.Invoke();
    }

    private void ShowHint(string text)
    {
        KeyHint.Text = text;
        KeyHint.Visibility = Visibility.Visible;
    }

    private void EndRecording()
    {
        Recording = false;
        string current = _settings?.HotKey ?? "";
        KeyChoice.Content = current.Length == 0 ? "点击设置" : current;
        ClearKey.Visibility = current.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        if (!_keyReady && current.Length != 0)
        {
            ShowHint("老板键不可用，请点击重新设置");
        }
        else
        {
            KeyHint.Visibility = Visibility.Collapsed;
        }
    }

    internal void CancelRecording()
    {
        if (Recording)
        {
            EndRecording();
        }
    }

    private void StopRecording(object sender, KeyboardFocusChangedEventArgs e) => CancelRecording();
    private void ClearKeyClick(object sender, RoutedEventArgs e) => SetKey("");

    private void SliderChanged(object sender, RoutedPropertyChangedEventArgs<double> e) => UpdateShared();
    private void CheckChanged(object sender, RoutedEventArgs e)
    {
        if (_settings == null)
        {
            return;
        }

        if (ReferenceEquals(sender, MaintainPresence))
        {
            _settings.MaintainPresence = MaintainPresence.IsChecked == true;
        }
        else if (ReferenceEquals(sender, AutoUpdate))
        {
            _settings.CheckForUpdates = AutoUpdate.IsChecked == true;
        }
        else
        {
            UpdateShared();
            return;
        }
        Changed?.Invoke();
    }

    internal void SetLightTheme(bool light)
    {
        _light = light;
        UpdatePreview();
    }

    private void EditColorsClick(object sender, RoutedEventArgs e)
    {
        if (_settings == null)
        {
            return;
        }

        PaletteWindow dialog = new(_settings, _light) { Owner = Window.GetWindow(this) };
        if (dialog.ShowDialog() != true)
        {
            return;
        }

        _settings.DarkColors = dialog.DarkColors;
        _settings.LightColors = dialog.LightColors;
        Changed?.Invoke();
    }

    private void UpdatePreview()
    {
        if (_settings == null)
        {
            return;
        }

        bool light = _settings.Theme switch
        {
            WindowTheme.Dark => false,
            WindowTheme.Light => true,
            _ => _light
        };
        TextContrastEffect.Apply(ForegroundPreview, _settings.HighContrast, _settings.ForegroundOpacity / 100d, light);
    }

    private void LayoutChanged(object sender, RoutedEventArgs e)
    {
        bool split = ReferenceEquals(sender, SplitColumns);
        if (_settings == null || (_settings.ChatLayout.Columns > 1) == split)
        {
            return;
        }

        _settings.ChatLayout = _settings.ChatLayout with { Columns = split ? 2 : 1 };
        Changed?.Invoke();
        if (split)
        {
            WorkspaceRequested?.Invoke();
        }
    }

    private void PresetOptionChanged(object sender, RoutedEventArgs e)
    {
        if (_settings == null)
        {
            return;
        }

        _settings.ShowComposer = ShowComposer.IsChecked == true;
        _settings.Composer = new ComposerOptions
        {
            Medal = ComposerMedal.IsChecked == true,
            Counter = ComposerCounter.IsChecked == true,
            Translation = ComposerTranslation.IsChecked == true,
            Style = ComposerStyle.IsChecked == true,
            Emoji = ComposerEmoji.IsChecked == true,
            Like = ComposerLike.IsChecked == true
        };
        _settings.ShowMessagePins = ShowMessagePins.IsChecked == true;
        Changed?.Invoke();
    }

    private void UpdateShared()
    {
        if (_settings == null)
        {
            return;
        }

        _settings.OnlyUnread = OnlyUnread.IsChecked == true;
        _settings.KeepImportantUnread = KeepImportantUnread.IsChecked == true;
        _settings.ShowTime = ShowTime.IsChecked == true;
        _settings.ShowNickname = ShowNickname.IsChecked == true;
        _settings.ShowRoomAdmin = ShowRoomAdmin.IsChecked == true;
        _settings.ShowUserTitle = ShowUserTitle.IsChecked == true;
        _settings.ShowChatBubble = ShowChatBubble.IsChecked == true;
        _settings.ShowWealthLevel = ShowWealthLevel.IsChecked == true;
        _settings.ShowMedals = ShowMedals.IsChecked == true;
        _settings.ShowMedalLevel = ShowMedalLevel.IsChecked == true;
        _settings.ShowGuardIcon = ShowGuardIcon.IsChecked == true;
        _settings.ShowEmoticons = ShowEmoticons.IsChecked == true;
        _settings.ShowGiftIcon = ShowGiftIcon.IsChecked == true;
        _settings.ShowGiftCount = ShowGiftCount.IsChecked == true;
        _settings.ShowGiftPrice = ShowGiftPrice.IsChecked == true;
        _settings.ShowBlindBox = ShowBlindBox.IsChecked == true;
        _settings.ShowSuperChatLabel = ShowSuperChatLabel.IsChecked == true;
        _settings.ShowSuperChatPrice = ShowSuperChatPrice.IsChecked == true;
        _settings.OnTop = OnTop.IsChecked == true;
        _settings.Opacity = (int)OpacitySlider.Value;
        _settings.ForegroundOpacity = (int)ForegroundSlider.Value;
        _settings.HighContrast = HighContrast.IsChecked == true;
        _settings.AnimationMode = AnimationOff.IsChecked == true ? AnimationMode.Off
            : AnimationAlways.IsChecked == true ? AnimationMode.Always : AnimationMode.Automatic;
        _settings.Theme = SystemMode.IsChecked == true ? WindowTheme.FollowSystem
            : BackgroundMode.IsChecked == true ? WindowTheme.FollowBackground
            : LightMode.IsChecked == true ? WindowTheme.Light : WindowTheme.Dark;
        UpdatePreview();
        _settings.FontSize = (int)FontSlider.Value;
        Changed?.Invoke();
    }

    internal void ShowPresence(string text) => PresenceStatus.Text = text;

    internal void ShowEntrance(string text) => PresenceStatus.ToolTip = text.Length > 0 ? text : null;

    private void AccountClick(object sender, RoutedEventArgs e) => AccountRequested?.Invoke();
    private void SpeechClick(object sender, RoutedEventArgs e) => SpeechRequested?.Invoke();
    private UpdateChannel SelectedChannel =>
        UpdateChannel.FromOptions(ChannelWpf.IsChecked == true, ChannelStandalone.IsChecked == true);

    private void ChannelClick(object sender, RoutedEventArgs e)
    {
        if (ChannelPanel.Visibility == Visibility.Visible)
        {
            ChannelPanel.Visibility = Visibility.Collapsed;
            return;
        }

        UpdateChannel current = UpdateChannel.Current;
        ChannelWpf.IsChecked = current.IsWpf;
        ChannelAvalonia.IsChecked = !current.IsWpf;
        ChannelFramework.IsChecked = !current.SelfContained;
        ChannelStandalone.IsChecked = current.SelfContained;
        ChannelPanel.Visibility = Visibility.Visible;
        RefreshChannel();
        ChannelPanel.BringIntoView();
    }

    private void ShowSource(UpdateSource source)
    {
        SourceGitHub.IsChecked = source == UpdateSource.GitHub;
        SourceDomestic.IsChecked = source == UpdateSource.Domestic;
        ChannelAction.ToolTip = $"更新源为 {source.DisplayName()}，当前使用 {UpdateChannel.Current.Name}";
    }

    private void SelectSource(object sender, RoutedEventArgs e) =>
        SourceRequested?.Invoke(ReferenceEquals(sender, SourceDomestic) ? UpdateSource.Domestic : UpdateSource.GitHub);

    private void RetryClick(object sender, RoutedEventArgs e) => RetryRequested?.Invoke();

    private void DismissRetryClick(object sender, RoutedEventArgs e) => RetryDismissed?.Invoke();

    private void SelectChannel(object sender, RoutedEventArgs e) => RefreshChannel();

    private void RefreshChannel()
    {
        UpdateChannel selected = SelectedChannel;
        ChannelHint.Text = selected == UpdateChannel.Current
            ? $"当前使用 {selected.Name}"
            : selected.Requirement;
        ApplyChannel.IsEnabled = selected != UpdateChannel.Current;
    }

    private void ApplyChannelClick(object sender, RoutedEventArgs e) => ChannelRequested?.Invoke(SelectedChannel);

    private void UpdateClick(object sender, RoutedEventArgs e) => UpdateRequested?.Invoke();
    private void RepositoryClick(object sender, RoutedEventArgs e) =>
        RepositoryRequested?.Invoke(AppVersion.RepositoryUrl);
    private void LicensesClick(object sender, RoutedEventArgs e) => LicensesRequested?.Invoke();
    private void TranslationClick(object sender, RoutedEventArgs e) => TranslationRequested?.Invoke(
        ReferenceEquals(sender, IncomingAction) ? TranslationArea.Incoming
        : ReferenceEquals(sender, DraftAction) ? TranslationArea.Draft : TranslationArea.Captions);

    internal void ShowTranslation(TranslationArea area, TranslationOptions options)
    {
        Button action = area switch
        {
            TranslationArea.Incoming => IncomingAction,
            TranslationArea.Draft => DraftAction,
            _ => TranslationAction
        };
        string service = options.Mode switch
        {
            TranslationMode.OpenAi => "兼容 API",
            TranslationMode.Ollama => "本机",
            TranslationMode.Baidu => "百度",
            TranslationMode.Google => "Google Cloud",
            _ => ""
        };
        action.Content = service.Length == 0 ? "关闭 · 设置" : $"{service} · {options.Source} → {options.Target}";
    }
    private void ManualModelClick(object sender, RoutedEventArgs e) => ManualModelRequested?.Invoke();

    internal void ShowUpdate(
        string button,
        string? message = null,
        bool busy = false,
        UpdateSource? source = null,
        string? retryQuestion = null)
    {
        if (source.HasValue)
        {
            ShowSource(source.Value);
        }
        SourceRetryQuestion.Text = retryQuestion;
        SourceRetryPanel.Visibility = retryQuestion == null ? Visibility.Collapsed : Visibility.Visible;
        SourceRetryPanel.IsEnabled = !busy;
        UpdateAction.Content = button;
        UpdateAction.IsEnabled = !busy;
        ChannelAction.IsEnabled = !busy;
        ChannelPanel.IsEnabled = !busy;
        UpdateStatus.Text = message;
        UpdateStatus.Visibility = string.IsNullOrEmpty(message) ? Visibility.Collapsed : Visibility.Visible;
        if (IsVisible && !string.IsNullOrEmpty(message))
        {
            FrameworkElement target = retryQuestion == null ? UpdateStatus : SourceRetryPanel;
            target.BringIntoView();
        }
    }

    private void ChooseFfmpegClick(object sender, RoutedEventArgs e)
    {
        if (_settings == null)
        {
            return;
        }

        OpenFileDialog dialog = new()
        {
            Title = "选择 FFmpeg 可执行文件",
            Filter = "FFmpeg (ffmpeg.exe)|ffmpeg.exe",
            CheckFileExists = true
        };
        if (dialog.ShowDialog(Window.GetWindow(this)) != true)
        {
            return;
        }

        if (FfmpegLocator.Find(dialog.FileName) == null)
        {
            FfmpegStatus.Text = "请选择本机的 ffmpeg.exe，已保留原设置";
            return;
        }
        _settings.FfmpegPath = dialog.FileName;
        CheckFfmpeg();
        Changed?.Invoke();
    }

    private void AutoFfmpegClick(object sender, RoutedEventArgs e)
    {
        if (_settings == null)
        {
            return;
        }

        _settings.FfmpegPath = null;
        CheckFfmpeg();
        Changed?.Invoke();
    }

    private void InstallFfmpegClick(object sender, RoutedEventArgs e) => FfmpegRequested?.Invoke();

    internal void ShowFfmpegProgress(string? message)
    {
        _ffmpegProgress = message;
        InstallFfmpeg.Content = message == null ? "安装" : "取消";
        InstallFfmpeg.ToolTip = message == null ? "确认来源后安装 FFmpeg" : "取消本次安装";
        CheckFfmpeg();
    }

    private async void CheckFfmpeg()
    {
        int check = ++_ffmpegCheck;
        if (_ffmpegProgress != null)
        {
            FfmpegStatus.Text = _ffmpegProgress;
            InstallFfmpeg.Visibility = Visibility.Visible;
            return;
        }
        string? preferred = _settings?.FfmpegPath;
        InstallFfmpeg.Visibility = Visibility.Collapsed;
        if (_settings == null)
        {
            return;
        }

        FfmpegStatus.Text = "正在检查安装位置…";
        string? path = await Task.Run(() => FfmpegSetup.Find(preferred));
        if (check != _ffmpegCheck)
        {
            return;
        }

        if (path == null && string.IsNullOrWhiteSpace(preferred))
        {
            InstallFfmpeg.Visibility = Visibility.Visible;
        }

        FfmpegStatus.Text = path ?? (string.IsNullOrWhiteSpace(preferred)
            ? "未找到，可点「安装」或选择 ffmpeg.exe"
            : "指定文件不可用，请重新选择或自动检测");
    }

    private void SelectLanguage(SpeechLanguage language)
    {
        bool simple = language == SpeechLanguage.LightweightChinese;
        SimpleChinese.IsChecked = simple;
        Multilingual.IsChecked = !simple;
        LanguagePanel.Visibility = simple ? Visibility.Collapsed : Visibility.Visible;
        foreach (RadioButton option in Languages.Children.OfType<RadioButton>())
        {
            option.IsChecked = Equals(option.Tag, language);
        }
    }

    private void LanguageClick(object sender, RoutedEventArgs e)
    {
        if (_settings == null || e.Source is not RadioButton { Tag: SpeechLanguage language } choice)
        {
            return;
        }

        SpeechLanguage previous = _settings.SpeechLanguage;
        if (!SpeechChoices.IsEnabled || (choice == Multilingual && previous != SpeechLanguage.LightweightChinese))
        {
            language = previous;
        }

        SelectLanguage(language);
        if (previous == language)
        {
            return;
        }

        _settings.SpeechLanguage = language;
        LanguageChanged?.Invoke(language);
        Changed?.Invoke();
    }

    internal void ShowSpeech(SpeechController speech, bool live)
    {
        bool multi = _settings != null && _settings.SpeechLanguage != SpeechLanguage.LightweightChinese;
        SpeechChoices.IsEnabled = !speech.Installing && !speech.Listening && _ffmpegProgress == null;
        ManualModel.IsEnabled = SpeechChoices.IsEnabled;
        AutoFfmpeg.IsEnabled = ChooseFfmpeg.IsEnabled = !speech.Listening && _ffmpegProgress == null;
        InstallFfmpeg.IsEnabled = !speech.Listening && !speech.Installing;
        SpeechChoices.Opacity = SpeechChoices.IsEnabled ? 1 : 0.6;
        SpeechProgress.Visibility = speech.Installing ? Visibility.Visible : Visibility.Collapsed;
        SpeechProgress.Value = speech.Percent;
        SpeechError.Text = speech.Error ?? speech.TranslationError;
        SpeechError.Visibility = string.IsNullOrEmpty(SpeechError.Text) ? Visibility.Collapsed : Visibility.Visible;
        SpeechAction.IsEnabled = _ffmpegProgress == null && (!speech.Installed || live || speech.Listening);
        (SpeechAction.Content, SpeechStatus.Text) = speech switch
        {
            { Installing: true } => ("取消", $"正在下载安装 · {speech.Percent}%"),
            { Installed: false } => ("下载安装", multi ? "SenseVoice · 约 249 MB · 分段识别" : "本机中文模型 · 约 34 MB"),
            { Listening: true } => ("停止", "本机转写中 · 停止后可切换语言"),
            _ when multi => (live ? "开启字幕" : "已安装", "SenseVoice · 本机分段识别"),
            _ when live => ("开启字幕", "当前直播间 · 仅在本机识别"),
            _ => ("已安装", "进入开播的房间后可开启字幕")
        };
        SpeechAction.ToolTip = speech.Installed
            ? "使用本机 FFmpeg 读取当前直播间的语音，不保存音频"
            : multi ? "五种语言共用同一个模型，自动模式会逐段判断语种。字幕翻译可单独开启。"
                : "下载中文 Zipformer 模型和本机推理组件，安装后可在语音直播间开启字幕";
    }
    private void ExitClick(object sender, RoutedEventArgs e) => ExitRequested?.Invoke();
    private void DiagnosticsClick(object sender, RoutedEventArgs e) => DiagnosticsRequested?.Invoke();

    private void ResetClick(object sender, RoutedEventArgs e) => ResetRequested?.Invoke();
}
