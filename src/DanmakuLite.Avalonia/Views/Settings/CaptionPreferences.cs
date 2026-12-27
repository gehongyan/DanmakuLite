using DanmakuLite.Desktop.Shell;
using DanmakuLite.Speech;

namespace DanmakuLite.Desktop.Views.Settings;

internal sealed class CaptionPreferences
{
    private readonly DesktopShell _shell;
    private readonly Button _toggle;
    private readonly ComboBox _language;
    private readonly TextBlock _state = Ui.Text("", "subtle", true);
    private readonly TextBlock _path = Ui.Text("", "subtle");
    private readonly Button _choose;
    private readonly Button _detect;
    private string? _lastPath;

    internal CaptionPreferences(DesktopShell shell)
    {
        _shell = shell;
        _lastPath = shell.Settings.FfmpegPath;
        _toggle = Ui.Button("", shell.Captions.Toggle, "link");
        _language = Fields.Choose(["轻量中文", "自动识别", "普通话", "粤语", "英语", "日语", "韩语"],
            (int)shell.Settings.SpeechLanguage, index =>
            {
                shell.Captions.ChangeLanguage((SpeechLanguage)index);
                shell.ScheduleSave();
                Update();
            });
        _choose = Ui.Button("选择文件", () => _ = shell.Captions.ChooseAsync(), "link");
        _detect = Ui.Button("自动检测", shell.Captions.Detect, "link");
    }

    internal Control Build()
    {
        Grid buttons = Ui.Row("*,Auto", _state, _toggle);
        Disclosure decoder = new("语音模型与 FFmpeg", () =>
        {
            Button instructions = Ui.Button("手动安装模型", () => _ = _shell.Captions.ManualAsync(_shell.Desktop),
                "link");
            return Ui.Stack(4, _path, Ui.Inline(2, _detect, _choose, instructions));
        });
        decoder.IsVisible = !_shell.Context.Demo;
        Update();
        return Fields.Section("实时字幕", Fields.Line("识别语言", _language), buttons, decoder);
    }

    internal void Update()
    {
        var speech = _shell.Speech;
        bool preparing = _shell.Captions.Preparing;
        _language.IsEnabled = !speech.Installing && !speech.Listening && !preparing;
        _choose.IsEnabled = _language.IsEnabled;
        _detect.IsEnabled = !speech.Listening && !speech.Installing;
        _detect.Content = preparing ? "取消" : "自动检测";
        _state.Text = _shell.Captions.Progress ?? speech.Error ?? (speech.Installing ? $"安装中  {speech.Percent}%"
            : speech.Listening ? "字幕识别中" : !speech.Installed ? "需要安装语音模型" : "字幕已关闭");
        _toggle.Content = preparing || speech.Installing ? "取消安装"
            : speech.Listening ? "关闭字幕" : !speech.Installed ? "安装模型" : "开启字幕";
        string? path = _shell.Settings.FfmpegPath;
        if (path != _lastPath)
        {
            _lastPath = path;
            _shell.ScheduleSave();
        }
        _path.Text = path ?? "使用自动检测的 FFmpeg";
    }
}
