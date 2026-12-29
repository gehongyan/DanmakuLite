using DanmakuLite.Desktop.Shell;
using DanmakuLite.Speech;

namespace DanmakuLite.Desktop.Views.Settings;

internal sealed class CaptionPreferences
{
    private readonly DesktopShell _shell;
    private readonly Button _toggle;
    private readonly Button _manual;
    private readonly SegmentPicker _model;
    private readonly SegmentPicker _language;
    private readonly TextBlock _state = Ui.Text("", "subtle", true);
    private readonly TextBlock _path = Ui.Text("", "subtle");
    private readonly TextBlock _error = Ui.Text("", "subtle", true);
    private readonly ProgressBar _progress = new() { Height = 3, Margin = new Thickness(0, 6, 0, 0) };
    private readonly Button _choose;
    private readonly Button _detect;
    private string? _lastPath;
    private bool Multilingual => _shell.Settings.SpeechLanguage != SpeechLanguage.LightweightChinese;

    internal CaptionPreferences(DesktopShell shell)
    {
        _shell = shell;
        _lastPath = shell.Settings.FfmpegPath;
        _toggle = Ui.Button("", shell.Captions.Toggle, "link");
        _language = new SegmentPicker(["自动", "普通话", "粤语", "英语", "日语", "韩语"],
            Math.Max(0, (int)shell.Settings.SpeechLanguage - 1), index => Change((SpeechLanguage)(index + 1)));
        _language.Margin = new Thickness(0, 5, 0, 0);
        _language.WrapBelow(300, 3);
        _model = new SegmentPicker(["轻量中文", "多语言"], Multilingual ? 1 : 0, index =>
        {
            _language.SetSelection(0);
            Change(index == 0 ? SpeechLanguage.LightweightChinese : SpeechLanguage.Auto);
        })
        { Width = 168 };
        _manual = Ui.Button("手动安装", () => _ = shell.Captions.ManualAsync(shell.Desktop), "link");
        _choose = Ui.Button("选择文件", () => _ = shell.Captions.ChooseAsync(), "link");
        _detect = Ui.Button("自动检测", shell.Captions.Detect, "link");
    }

    private void Change(SpeechLanguage language)
    {
        _shell.Captions.ChangeLanguage(language);
        _shell.ScheduleSave();
        Update();
    }

    internal Control Build()
    {
        _state.FontSize = 11;
        _state.Margin = new Thickness(0, 2, 0, 0);
        Grid models = Ui.Row("*,Auto,Auto", Ui.Stack(0, Ui.Text("实时语音转文字"), _state), _manual, _toggle);
        models.Margin = new Thickness(0, 6, 0, 0);
        Grid decoder = Ui.Row("*,Auto,Auto", Ui.Text("FFmpeg"), _detect, _choose);
        decoder.Margin = new Thickness(0, 5, 0, 0);
        _error.Bind(TextBlock.ForegroundProperty, _error.GetResourceObservable("Danger"));
        Update();
        return Ui.Stack(0, Fields.Title("字幕"), Fields.Line("字幕语言", _model), _language, models,
            _progress, _error, decoder, _path, Fields.Rule(6));
    }

    internal void Update()
    {
        var speech = _shell.Speech;
        bool live = _shell.Session is { Room.IsLive: true };
        bool preparing = _shell.Captions.Preparing;
        bool configure = !speech.Installing && !speech.Listening && !preparing;
        bool local = !_shell.Context.Demo;
        _language.IsVisible = Multilingual;
        _language.IsEnabled = _model.IsEnabled = configure;
        _manual.IsEnabled = _choose.IsEnabled = configure && local;
        _detect.IsEnabled = local && !speech.Listening && !speech.Installing;
        _detect.Content = preparing ? "取消" : "自动检测";
        _progress.IsVisible = speech.Installing;
        _progress.Value = speech.Percent;
        _error.Text = speech.Error ?? speech.TranslationError;
        _error.IsVisible = !string.IsNullOrEmpty(_error.Text);
        _toggle.IsEnabled = !preparing && (!speech.Installed || live || speech.Listening);
        (_toggle.Content, _state.Text) = speech switch
        {
            { Installing: true } => ("取消", $"正在下载安装 · {speech.Percent}%"),
            { Installed: false } => ("下载安装", Multilingual ? "SenseVoice · 约 249 MB · 分段识别" : "本机中文模型 · 约 34 MB"),
            { Listening: true } => ("停止", "本机转写中 · 停止后可切换语言"),
            _ when !local => ("开启字幕", "离线演示 · 使用模拟字幕"),
            _ when Multilingual => (live ? "开启字幕" : "已安装", "SenseVoice · 本机分段识别"),
            _ when live => ("开启字幕", "当前直播间 · 仅在本机识别"),
            _ => ("已安装", "进入开播的房间后可开启字幕")
        };
        string? path = _shell.Settings.FfmpegPath;
        if (path != _lastPath)
        {
            _lastPath = path;
            _shell.ScheduleSave();
        }
        _path.Text = _shell.Captions.Progress ?? path ?? (local ? "使用自动检测的 FFmpeg" : "离线演示不使用 FFmpeg");
        ToolTip.SetTip(_path, _path.Text);
    }
}
