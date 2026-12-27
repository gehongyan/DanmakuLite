using System.Windows.Controls.Primitives;
using DanmakuLite.Themes;
using DanmakuLite.Translation;

namespace DanmakuLite.Views;

/// <summary>编辑翻译服务、语言与消息翻译选项。</summary>
public partial class TranslationWindow
{
    internal const string BaiduCaptionNotice = "百度翻译服务协议不允许客户端缓存译文。仅当前句显示译文，回看只显示原文。";
    private readonly TranslationProfile _profile;
    private readonly TranslationOptions _original;
    private readonly Func<TranslationOptions, CaptionTranslator> _translator;
    private readonly HashSet<PasswordBox> _cleared = [];
    private CancellationTokenSource? _download;
    private CancellationTokenSource? _listing;
    private CancellationTokenSource? _testing;

    internal TranslationOptions Result { get; private set; }
    internal string? NewApiKey { get; private set; }
    internal string? NewBaiduSecret { get; private set; }
    internal string? NewGoogleKey { get; private set; }

    internal TranslationWindow(TranslationProfile profile, TranslationArea area, Func<TranslationOptions, CaptionTranslator> translator)
    {
        _profile = profile;
        _translator = translator;
        var options = profile.For(area);
        _original = Result = options;
        InitializeComponent();
        var (title, purpose, data) = area switch
        {
            TranslationArea.Incoming => ("接收弹幕", "只翻译正在浏览的新文字弹幕。消息较多时会跳过部分翻译。", "接收的弹幕正文"),
            TranslationArea.Draft => ("待发弹幕", "点击输入框旁的「文A」预览。采用译文只会替换草稿，仍需手动发送。", "你点「文A」时的草稿"),
            _ => ("主播字幕", "翻译主播语音转写结果。译文仅在你的字幕栏显示，不会发到直播间。", "识别完成的字幕原文")
        };
        AreaTitle.Text = title + "翻译";
        Title = "浮幕 · " + AreaTitle.Text;
        AreaNote.Text = purpose;
        RemoteNote.Text = $"所选服务会收到{data}，可能产生费用。同一服务的凭据和接口配置在三个区域共用。";
        BaiduHistory.Visibility = area == TranslationArea.Captions ? Visibility.Visible : Visibility.Collapsed;
        BaiduHistory.Text = BaiduCaptionNotice;
        ShowOriginal.IsChecked = options.ShowOriginal;
        if (area == TranslationArea.Draft) ShowOriginal.Visibility = Visibility.Collapsed;
        if (area == TranslationArea.Captions)
        {
            ShowOriginal.Content = "收起字幕列表时同时显示原文和译文";
            ShowOriginal.ToolTip = "展开后，已有译文与原文会一同显示。仅能显示一行时优先显示译文。";
        }
        MaxHeight = SystemParameters.WorkArea.Height;
        Width = Math.Min(Width, SystemParameters.WorkArea.Width);
        AddLanguages(Sources, ["自动检测", "中文", "粤语", "英语", "日语", "韩语"], options.Source);
        AddLanguages(Targets, ["简体中文", "繁体中文", "英语", "日语", "韩语", "粤语"], options.Target);
        Sources.AddHandler(ToggleButton.CheckedEvent, new RoutedEventHandler(LanguageChanged));
        Targets.AddHandler(ToggleButton.CheckedEvent, new RoutedEventHandler(LanguageChanged));
        Endpoint.Text = options.Endpoint;
        Model.Text = options.Model;
        LocalModel.Text = options.OllamaModel;
        foreach (var picker in new[] { Model, LocalModel })
        {
            picker.AddHandler(TextBoxBase.TextChangedEvent, new TextChangedEventHandler(ModelChanged));
            picker.SelectionChanged += (_, _) => ResetTest();
        }
        BaiduAppId.Text = options.BaiduAppId;
        ClearBaidu.IsEnabled = HasBaiduSecret;
        ClearGoogle.IsEnabled = HasGoogleKey;
        var mode = options.Mode switch
        {
            TranslationMode.Ollama => Ollama,
            TranslationMode.OpenAi => OpenAi,
            TranslationMode.Baidu => Baidu,
            TranslationMode.Google => Google,
            _ => Off
        };
        mode.IsChecked = true;
        UpdateKeyHint();
    }

    /// <inheritdoc/>
    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        ThemePalette.ApplyFromOwner(this);
    }

    private void AddLanguages(Panel panel, string[] choices, string selected)
    {
        if (!choices.Contains(selected)) selected = choices[0];
        foreach (var choice in choices)
        {
            var button = new RadioButton
            {
                Content = choice, IsChecked = choice == selected, FontSize = 12,
                Style = this.RequireResource<Style>("SegmentChoice")
            };
            panel.Children.Add(button);
        }
    }

    private static string Selected(Panel panel) =>
        (string)panel.Children.OfType<RadioButton>().First(button => button.IsChecked == true).Content;

    private void LanguageChanged(object sender, RoutedEventArgs e)
    {
        ResetTest();
        UpdateLanguages();
    }

    private void UpdateLanguages()
    {
        MarkUnavailable(Sources, Selected(Targets));
        MarkUnavailable(Targets, Selected(Sources));

        void MarkUnavailable(Panel group, string other)
        {
            foreach (var button in group.Children.OfType<RadioButton>())
            {
                button.IsEnabled = !Equals(button.Content, other) && !(Google.IsChecked == true && button.Content is "粤语");
                button.Opacity = button.IsEnabled ? 1 : 0.4;
            }
        }
    }

    private void ModeChanged(object sender, RoutedEventArgs e)
    {
        ResetTest();
        CancelListing();
        Local.Visibility = LocalModel.Visibility = Ollama.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        Remote.Visibility = Model.Visibility = OpenAi.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        ModelSettings.Visibility = OpenAi.IsChecked == true || Ollama.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        Test.Visibility = Off.IsChecked == true ? Visibility.Collapsed : Visibility.Visible;
        UpdateModelHint();
        BaiduSettings.Visibility = Baidu.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        GoogleSettings.Visibility = Google.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        OffHint.Visibility = Off.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        Languages.IsEnabled = Off.IsChecked != true;
        ShowOriginal.IsEnabled = Languages.IsEnabled;
        RemoteNote.Visibility = OpenAi.IsChecked == true || Baidu.IsChecked == true || Google.IsChecked == true
            ? Visibility.Visible : Visibility.Collapsed;
        Languages.Opacity = Languages.IsEnabled ? 1 : 0.5;
        UpdateLanguages();
    }

    private bool HasSavedKey => !string.IsNullOrEmpty(_profile.ApiKey);
    private bool HasBaiduSecret => !string.IsNullOrEmpty(_profile.BaiduSecret);
    private bool HasGoogleKey => !string.IsNullOrEmpty(_profile.GoogleKey);

    // 地址变化后，旧密钥和为上一地址刚输入的密钥都不能用于新服务。
    private bool EndpointModified => Endpoint.Text.Trim() != _original.Endpoint;
    private bool BaiduIdModified => BaiduAppId.Text.Trim() != _original.BaiduAppId;

    private void EndpointChanged(object sender, TextChangedEventArgs e)
    {
        ApiKey.Clear();
        InvalidateModels();
        UpdateKeyHint();
    }

    private void BaiduAppIdChanged(object sender, TextChangedEventArgs e)
    {
        BaiduSecret.Clear();
        ResetTest();
        UpdateKeyHint();
    }

    private void KeyChanged(object sender, RoutedEventArgs e)
    {
        if (ReferenceEquals(sender, ApiKey)) InvalidateModels();
        else ResetTest();
        UpdateKeyHint();
    }

    private void ClearKeyClick(object sender, RoutedEventArgs e)
    {
        var field = ReferenceEquals(sender, ClearBaidu) ? BaiduSecret : ReferenceEquals(sender, ClearGoogle) ? GoogleKey : ApiKey;
        _cleared.Add(field);
        field.Clear();
        KeyChanged(field, e);
    }

    private void UpdateKeyHint()
    {
        const string keep = "已保存，留空保留原密钥";
        Update(ApiKey, KeyHint, !HasSavedKey ? "无需鉴权的服务可留空" :
            EndpointModified ? "地址已修改，请输入新密钥或点「清除密钥」" : keep);
        Update(BaiduSecret, BaiduHint, !HasBaiduSecret ? "请输入百度翻译密钥" :
            BaiduIdModified ? "App ID 已修改，请重新输入百度翻译密钥" : keep);
        Update(GoogleKey, GoogleHint, HasGoogleKey ? keep : "请输入 Google Cloud API 密钥");

        void Update(PasswordBox field, TextBlock hint, string text)
        {
            using var secret = field.SecurePassword;
            if (secret.Length > 0) _cleared.Remove(field);
            hint.Visibility = secret.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            hint.Text = !_cleared.Contains(field) ? text :
                field == ApiKey ? "保存后清除密钥" : "保存后清除该服务的密钥并关闭翻译";
        }
    }

    private void SaveClick(object sender, RoutedEventArgs e)
    {
        if (TrySave()) DialogResult = true;
    }

    private TranslationMode Mode => Baidu.IsChecked == true ? TranslationMode.Baidu :
        Google.IsChecked == true ? TranslationMode.Google :
        OpenAi.IsChecked == true ? TranslationMode.OpenAi :
        Ollama.IsChecked == true ? TranslationMode.Ollama : TranslationMode.Off;

    internal bool TrySave()
    {
        if (_download != null || !TryRead(out var next, out var key)) return false;
        Result = next;
        NewApiKey = Mode == TranslationMode.OpenAi ? key : null;
        NewBaiduSecret = Mode == TranslationMode.Baidu ? key : null;
        NewGoogleKey = Mode == TranslationMode.Google ? key : null;
        return true;
    }

    // 加载列表、试译和保存共用地址与密钥校验。仅保存会修改窗口的返回值。
    private bool TryRead(out TranslationOptions next, out string? key, bool modelsOnly = false)
    {
        next = _original with { Mode = Mode, Source = Selected(Sources), Target = Selected(Targets), ShowOriginal = ShowOriginal.IsChecked == true };
        var field = next.Mode switch
        {
            TranslationMode.OpenAi => ApiKey,
            TranslationMode.Baidu => BaiduSecret,
            TranslationMode.Google => GoogleKey,
            _ => null
        };
        key = null;
        if (field != null)
        {
            if (_cleared.Contains(field))
            {
                key = "";
                if (field != ApiKey) next = _original with { Mode = TranslationMode.Off };
            }
            else if (field.Password is { Length: > 0 } entered)
            {
                key = entered.Trim();
                if (key.Length is 0 or > 4096 || key.Any(c => c is < '!' or > '~')) return Fail("请检查密钥格式。");
            }
        }
        if (!modelsOnly && next.Mode != TranslationMode.Off && next.Source == next.Target)
            return Fail("请选择不同的原文和目标语言。");

        if (next.Mode == TranslationMode.Ollama)
        {
            next = next with { OllamaModel = LocalModel.Text.Trim() };
        }
        else if (next.Mode == TranslationMode.OpenAi)
        {
            next = next with { Endpoint = Endpoint.Text.Trim(), Model = Model.Text.Trim() };
            try { _ = ChatTranslator.ChatEndpoint(next.Endpoint); }
            catch (InvalidOperationException error) { return Fail(error.Message); }
            catch (UriFormatException) { return Fail("请填写有效的 API 地址，例如 https://api.openai.com/v1。"); }
            if (key == null && HasSavedKey && EndpointModified) return Fail("地址已修改，请输入新密钥或点「清除密钥」。");
        }
        else if (next.Mode == TranslationMode.Baidu)
        {
            next = next with { BaiduAppId = BaiduAppId.Text.Trim() };
            if (next.BaiduAppId.Length is 0 or > 64 || !next.BaiduAppId.All(char.IsAsciiDigit))
                return Fail("请填写有效的百度翻译 App ID，仅可输入数字。");
            if (key == null && (!HasBaiduSecret || BaiduIdModified)) return Fail("请为当前 App ID 输入百度翻译密钥。");
        }
        else if (next.Mode == TranslationMode.Google)
        {
            if (next.Source == "粤语" || next.Target == "粤语") return Fail("Google Cloud 暂不支持粤语，请调整语言。");
            if (key == null && !HasGoogleKey) return Fail("请输入 Google Cloud API 密钥。");
        }
        if (!modelsOnly && next.Mode is TranslationMode.Ollama or TranslationMode.OpenAi)
        {
            var model = next.Mode == TranslationMode.Ollama ? next.OllamaModel : next.Model;
            if (model.Length is 0 or > 256 || model.Any(char.IsControl)) return Fail("请填写有效的模型名称。");
        }
        return true;
    }

    private bool Fail(string message)
    {
        Error.Text = message;
        Error.Visibility = Visibility.Visible;
        return false;
    }

    private ComboBox ActivePicker => Mode == TranslationMode.Ollama ? LocalModel : Model;

    private void UpdateModelHint()
    {
        int count = ActivePicker.Items.Count;
        ModelHint.Text = count == 0 ? "展开列表加载模型，也可手动输入名称。" : $"共 {count} 个模型，可从列表选择或手动输入。";
    }

    private static void SetModels(ComboBox picker, IReadOnlyList<string>? names)
    {
        // 重置 ItemsSource 会连带清空之前选中的文本，保留手填和已保存的模型名。
        var current = picker.Text;
        picker.ItemsSource = names;
        picker.Text = current;
    }

    private void CancelListing()
    {
        _listing?.Cancel();
        _listing = null;
        RefreshModels.IsEnabled = true;
    }

    private void InvalidateModels()
    {
        ResetTest();
        CancelListing();
        SetModels(Model, null);
        UpdateModelHint();
    }

    private async void ModelsOpened(object sender, EventArgs e)
    {
        if (ActivePicker.Items.Count == 0) await LoadModelsAsync();
    }

    private async void RefreshModelsClick(object sender, RoutedEventArgs e)
    {
        await LoadModelsAsync();
    }

    internal async Task LoadModelsAsync()
    {
        if (_listing != null || _download != null || Mode is not (TranslationMode.OpenAi or TranslationMode.Ollama)) return;
        ResetTest();
        var picker = ActivePicker;
        if (!TryRead(out var options, out var key, modelsOnly: true))
        {
            picker.IsDropDownOpen = false;
            return;
        }
        using var request = _listing = new CancellationTokenSource();
        RefreshModels.IsEnabled = false;
        ModelHint.Text = "正在获取模型列表…";
        try
        {
            var names = await _translator(options).ListModelsAsync(options, key ?? _profile.KeyFor(options.Mode), request.Token);
            if (request.IsCancellationRequested) return;
            SetModels(picker, names);
            UpdateModelHint();
            if (names.Count == 0)
            {
                picker.IsDropDownOpen = false;
                ModelHint.Text = options.Mode == TranslationMode.Ollama
                    ? "Ollama 没有可用模型，可下载下方默认模型或手动输入。"
                    : "服务未返回可用模型，请手动输入名称。";
            }
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested) { }
        catch (InvalidOperationException error)
        {
            if (request.IsCancellationRequested) return;
            picker.IsDropDownOpen = false;
            ModelHint.Text = error.Message + " 可手动输入模型名称。";
        }
        finally
        {
            if (_listing == request)
            {
                _listing = null;
                RefreshModels.IsEnabled = true;
            }
        }
    }

    private void ModelChanged(object sender, TextChangedEventArgs e) => ResetTest();

    private void ResetTest()
    {
        _testing?.Cancel();
        _testing = null;
        Test.Content = "测试翻译";
        TestPreview.Visibility = Error.Visibility = GoogleCredit.Visibility = Visibility.Collapsed;
        TestResult.Text = "";
    }

    private async void TestClick(object sender, RoutedEventArgs e) => await TestTranslationAsync();

    internal async Task TestTranslationAsync()
    {
        bool cancel = _testing != null;
        ResetTest();
        if (cancel || _download != null || Mode == TranslationMode.Off || !TryRead(out var options, out var key)) return;
        if (options.Mode == TranslationMode.Off)
        {
            Fail("已选择清除密钥，请重新输入密钥后测试。");
            return;
        }
        if (_listing != null)
        {
            CancelListing();
            UpdateModelHint();
        }
        string sample = options.Source switch
        {
            "日语" => "こんにちは、配信へようこそ！",
            "韩语" => "안녕하세요, 방송에 오신 것을 환영합니다!",
            "粤语" => "大家好，歡迎嚟睇直播！",
            "英语" => "Hello, welcome to the live stream!",
            "自动检测" when options.Target != "英语" => "Hello, welcome to the live stream!",
            _ => "大家好，欢迎来到直播间！"
        };
        using var request = _testing = new CancellationTokenSource();
        Test.Content = "取消测试";
        Sample.Text = sample;
        TestResult.Text = "正在翻译…";
        TestPreview.Visibility = Visibility.Visible;
        TestPreview.BringIntoView();
        try
        {
            var translated = await _translator(options).TranslateAsync(options, key ?? _profile.KeyFor(options.Mode), sample, request.Token);
            if (request.IsCancellationRequested) return;
            TestResult.Text = translated;
            if (options.Mode == TranslationMode.Google) GoogleCredit.Visibility = Visibility.Visible;
            TestPreview.BringIntoView();
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested) { }
        catch (InvalidOperationException error)
        {
            if (request.IsCancellationRequested) return;
            TestPreview.Visibility = Visibility.Collapsed;
            Fail(error.Message);
        }
        finally
        {
            if (_testing == request)
            {
                _testing = null;
                Test.Content = "测试翻译";
            }
        }
    }

    private async void DownloadClick(object sender, RoutedEventArgs e) =>
        await RequestDownloadAsync(message => MessageBox.Show(this, message, "下载本机翻译模型",
            MessageBoxButton.OKCancel, MessageBoxImage.Question, MessageBoxResult.Cancel) == MessageBoxResult.OK);

    internal async Task RequestDownloadAsync(Func<string, bool> confirm)
    {
        if (_download != null)
        {
            Download.IsEnabled = false;
            _download.Cancel();
            return;
        }
        const string location = @"默认保存到 %USERPROFILE%\.ollama\models，可由 Ollama 服务的 OLLAMA_MODELS 设置覆盖。";
        if (Ollama.IsChecked != true || !confirm("将通过本机 Ollama 下载字幕翻译模型 qwen3:1.7b，约 1.4 GB。\n\n" +
            location + "\n\n确认开始下载吗？")) return;
        using var request = _download = new CancellationTokenSource();
        CancelListing();
        ResetTest();
        UpdateModelHint();
        Test.IsEnabled = ModelSettings.IsEnabled = Save.IsEnabled = Modes.IsEnabled = false;
        DownloadHelp.Visibility = Error.Visibility = Visibility.Collapsed;
        Download.Content = "取消下载";
        DownloadStatus.Text = "正在连接本机 Ollama…";
        ProgressBar.Visibility = Visibility.Visible;
        ProgressBar.IsIndeterminate = true;
        CancellationToken token = request.Token;
        var progress = new Progress<int>(percent =>
        {
            if (_download?.Token != token || token.IsCancellationRequested) return;
            ProgressBar.IsIndeterminate = false;
            ProgressBar.Value = Math.Clamp(percent, 0, 100);
            DownloadStatus.Text = $"正在下载 · {ProgressBar.Value}%";
        });
        try
        {
            await _translator(_original with { Mode = TranslationMode.Ollama }).PullAsync(progress, token);
            request.Token.ThrowIfCancellationRequested();
            SetModels(LocalModel, null);
            LocalModel.Text = ChatTranslator.DefaultOllamaModel;
            UpdateModelHint();
            DownloadStatus.Text = "模型已就绪";
        }
        catch (Exception) when (request.IsCancellationRequested) { DownloadStatus.Text = "已取消下载"; }
        catch (Exception)
        {
            DownloadStatus.Text = "下载失败，可重试";
            DownloadHelp.Text = "请启动本机 Ollama，检查网络和磁盘空间后重试。也可在终端手动运行\n" +
                "ollama pull qwen3:1.7b\n" + location;
            DownloadHelp.Visibility = Visibility.Visible;
            DownloadHelp.BringIntoView();
        }
        finally
        {
            _download = null;
            ProgressBar.Visibility = Visibility.Collapsed;
            ProgressBar.IsIndeterminate = false;
            Download.Content = "下载模型";
            Test.IsEnabled = ModelSettings.IsEnabled = Download.IsEnabled = Save.IsEnabled = Modes.IsEnabled = true;
        }
    }

    /// <inheritdoc/>
    protected override void OnClosed(EventArgs e)
    {
        CancelListing();
        ResetTest();
        _download?.Cancel();
        ApiKey.Clear();
        BaiduSecret.Clear();
        GoogleKey.Clear();
        base.OnClosed(e);
    }
}
