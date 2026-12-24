using DanmakuLite.Themes;
using DanmakuLite.Translation;

namespace DanmakuLite.Views;

public partial class TranslationWindow : Window
{
    private readonly TranslationOptions _original;
    private readonly bool _hasSavedKey;
    private readonly bool _hasBaiduSecret;
    private readonly bool _hasGoogleKey;
    private readonly HashSet<PasswordBox> _cleared = [];
    private readonly Func<IProgress<int>, CancellationToken, Task> _pull;
    private CancellationTokenSource? _download;

    internal TranslationOptions Result { get; private set; }
    internal string? NewApiKey { get; private set; }
    internal string? NewBaiduSecret { get; private set; }
    internal string? NewGoogleKey { get; private set; }

    internal TranslationWindow(TranslationOptions options, bool hasSavedKey,
        Func<IProgress<int>, CancellationToken, Task> pull, bool hasBaiduSecret = false, bool hasGoogleKey = false,
        TranslationArea area = TranslationArea.Captions)
    {
        _original = Result = options;
        _hasSavedKey = hasSavedKey;
        _hasBaiduSecret = hasBaiduSecret;
        _hasGoogleKey = hasGoogleKey;
        _pull = pull;
        InitializeComponent();
        var (title, purpose, data) = area switch
        {
            TranslationArea.Incoming => ("收到的弹幕", "只翻译正在浏览的新文字弹幕。消息较多时会跳过部分翻译。", "收到的弹幕正文"),
            TranslationArea.Draft => ("待发弹幕", "点击输入框旁的「文A」预览。采用译文只会替换草稿，仍需手动发送。", "你点「文A」时的草稿"),
            _ => ("主播字幕", "翻译主播语音转写结果。译文仅在你的字幕栏显示，不会发到直播间。", "识别完成的字幕原文")
        };
        AreaTitle.Text = title + "翻译";
        Title = "浮幕 · " + AreaTitle.Text;
        AreaNote.Text = purpose;
        RemoteNote.Text = $"所选服务会收到{data}，可能产生费用。同一服务的凭据和接口配置在三个区域共用。";
        BaiduHistory.Visibility = area == TranslationArea.Captions ? Visibility.Visible : Visibility.Collapsed;
        ShowOriginal.IsChecked = options.ShowOriginal;
        if (area == TranslationArea.Draft) ShowOriginal.Visibility = Visibility.Collapsed;
        if (area == TranslationArea.Captions) ShowOriginal.ToolTip = "迷你模式优先显示单行译文，悬停查看原文。";
        MaxHeight = SystemParameters.WorkArea.Height;
        Width = Math.Min(Width, SystemParameters.WorkArea.Width);
        AddLanguages(Sources, ["自动检测", "中文", "粤语", "英语", "日语", "韩语"], options.Source);
        AddLanguages(Targets, ["简体中文", "繁体中文", "英语", "日语", "韩语", "粤语"], options.Target);
        Sources.AddHandler(RadioButton.CheckedEvent, new RoutedEventHandler(LanguageChanged));
        Targets.AddHandler(RadioButton.CheckedEvent, new RoutedEventHandler(LanguageChanged));
        Endpoint.Text = options.Endpoint;
        Model.Text = options.Model;
        BaiduAppId.Text = options.BaiduAppId;
        ClearBaidu.IsEnabled = hasBaiduSecret;
        ClearGoogle.IsEnabled = hasGoogleKey;
        var mode = options.Mode switch
        {
            TranslationMode.Ollama => Ollama,
            TranslationMode.OpenAI => OpenAI,
            TranslationMode.Baidu => Baidu,
            TranslationMode.Google => Google,
            _ => Off
        };
        mode.IsChecked = true;
        UpdateKeyHint();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        bool light = Owner?.TryFindResource("Ink") is SolidColorBrush { Color.R: < 128 };
        ThemePalette.Apply(this, light);
        Background = new SolidColorBrush(ThemePalette.Background(light));
    }

    private void AddLanguages(Panel panel, string[] choices, string selected)
    {
        if (!choices.Contains(selected)) selected = choices[0];
        foreach (var choice in choices)
        {
            var button = new RadioButton
            {
                Content = choice, IsChecked = choice == selected, FontSize = 12,
                Style = (Style)FindResource("SegmentChoice")
            };
            panel.Children.Add(button);
        }
    }

    private static string Selected(Panel panel) =>
        (string)panel.Children.OfType<RadioButton>().First(button => button.IsChecked == true).Content;

    private void LanguageChanged(object sender, RoutedEventArgs e) => UpdateLanguages();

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
        Local.Visibility = Ollama.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        Remote.Visibility = OpenAI.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        BaiduSettings.Visibility = Baidu.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        GoogleSettings.Visibility = Google.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        OffHint.Visibility = Off.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        Languages.IsEnabled = Off.IsChecked != true;
        ShowOriginal.IsEnabled = Languages.IsEnabled;
        RemoteNote.Visibility = OpenAI.IsChecked == true || Baidu.IsChecked == true || Google.IsChecked == true
            ? Visibility.Visible : Visibility.Collapsed;
        Languages.Opacity = Languages.IsEnabled ? 1 : 0.5;
        UpdateLanguages();
        Error.Visibility = Visibility.Collapsed;
    }

    // 地址变化后，旧密钥和为上一地址刚输入的密钥都不能用于新服务。
    private bool EndpointModified => Endpoint.Text.Trim() != _original.Endpoint;
    private bool BaiduIdModified => BaiduAppId.Text.Trim() != _original.BaiduAppId;

    private void EndpointChanged(object sender, TextChangedEventArgs e)
    {
        ApiKey.Clear();
        UpdateKeyHint();
    }

    private void BaiduAppIdChanged(object sender, TextChangedEventArgs e)
    {
        BaiduSecret.Clear();
        UpdateKeyHint();
    }

    private void KeyChanged(object sender, RoutedEventArgs e) => UpdateKeyHint();

    private void ClearKeyClick(object sender, RoutedEventArgs e)
    {
        var field = sender == ClearBaidu ? BaiduSecret : sender == ClearGoogle ? GoogleKey : ApiKey;
        _cleared.Add(field);
        field.Clear();
        UpdateKeyHint();
        Error.Visibility = Visibility.Collapsed;
    }

    private void UpdateKeyHint()
    {
        const string keep = "已保存，留空保留原密钥";
        Update(ApiKey, KeyHint, !_hasSavedKey ? "无需鉴权的服务可留空" :
            EndpointModified ? "地址已修改，请输入新密钥或点「清除密钥」" : keep);
        Update(BaiduSecret, BaiduHint, !_hasBaiduSecret ? "请输入百度翻译密钥" :
            BaiduIdModified ? "App ID 已修改，请重新输入百度翻译密钥" : keep);
        Update(GoogleKey, GoogleHint, _hasGoogleKey ? keep : "请输入 Google Cloud API 密钥");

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

    internal bool TrySave()
    {
        if (_download != null) return false;
        var mode = Baidu.IsChecked == true ? TranslationMode.Baidu :
            Google.IsChecked == true ? TranslationMode.Google :
            OpenAI.IsChecked == true ? TranslationMode.OpenAI :
            Ollama.IsChecked == true ? TranslationMode.Ollama : TranslationMode.Off;
        var next = _original with { Mode = mode, Source = Selected(Sources), Target = Selected(Targets), ShowOriginal = ShowOriginal.IsChecked == true };
        var field = mode switch
        {
            TranslationMode.OpenAI => ApiKey,
            TranslationMode.Baidu => BaiduSecret,
            TranslationMode.Google => GoogleKey,
            _ => null
        };
        string? key = null;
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
        if (next.Mode != TranslationMode.Off && next.Source == next.Target)
            return Fail("请选择不同的原文和目标语言。");

        if (next.Mode == TranslationMode.OpenAI)
        {
            next = next with { Endpoint = Endpoint.Text.Trim(), Model = Model.Text.Trim() };
            try { _ = CaptionTranslator.ChatEndpoint(next.Endpoint); }
            catch (InvalidOperationException error) { return Fail(error.Message); }
            catch (UriFormatException) { return Fail("请填写有效的 API 地址，例如 https://api.openai.com/v1。"); }
            if (next.Model.Length is 0 or > 256 || next.Model.Any(char.IsControl)) return Fail("请填写有效的模型名称。");
            if (key == null && _hasSavedKey && EndpointModified) return Fail("地址已修改，请输入新密钥或点「清除密钥」。");
        }
        else if (next.Mode == TranslationMode.Baidu)
        {
            next = next with { BaiduAppId = BaiduAppId.Text.Trim() };
            if (next.BaiduAppId.Length is 0 or > 64 || !next.BaiduAppId.All(char.IsAsciiDigit))
                return Fail("请填写有效的百度翻译 App ID，仅可输入数字。");
            if (key == null && (!_hasBaiduSecret || BaiduIdModified)) return Fail("请为当前 App ID 输入百度翻译密钥。");
        }
        else if (next.Mode == TranslationMode.Google)
        {
            if (next.Source == "粤语" || next.Target == "粤语") return Fail("Google Cloud 暂不支持粤语，请调整语言。");
            if (key == null && !_hasGoogleKey) return Fail("请输入 Google Cloud API 密钥。");
        }
        Result = next;
        NewApiKey = mode == TranslationMode.OpenAI ? key : null;
        NewBaiduSecret = mode == TranslationMode.Baidu ? key : null;
        NewGoogleKey = mode == TranslationMode.Google ? key : null;
        return true;
    }

    private bool Fail(string message)
    {
        Error.Text = message;
        Error.Visibility = Visibility.Visible;
        return false;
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
        Save.IsEnabled = Modes.IsEnabled = false;
        DownloadHelp.Visibility = Error.Visibility = Visibility.Collapsed;
        Download.Content = "取消下载";
        DownloadStatus.Text = "正在连接本机 Ollama…";
        ProgressBar.Visibility = Visibility.Visible;
        ProgressBar.IsIndeterminate = true;
        var progress = new Progress<int>(percent =>
        {
            if (_download != request || request.IsCancellationRequested) return;
            ProgressBar.IsIndeterminate = false;
            ProgressBar.Value = Math.Clamp(percent, 0, 100);
            DownloadStatus.Text = $"正在下载 · {ProgressBar.Value}%";
        });
        try
        {
            await _pull(progress, request.Token);
            request.Token.ThrowIfCancellationRequested();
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
            Download.IsEnabled = Save.IsEnabled = Modes.IsEnabled = true;
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        _download?.Cancel();
        ApiKey.Clear();
        BaiduSecret.Clear();
        GoogleKey.Clear();
        base.OnClosed(e);
    }
}
