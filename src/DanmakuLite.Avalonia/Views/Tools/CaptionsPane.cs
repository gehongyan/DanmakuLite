using Avalonia.Automation;
using DanmakuLite.Desktop.Shell;
using DanmakuLite.Services.Captions;
using DanmakuLite.Translation;

namespace DanmakuLite.Desktop.Views.Tools;

internal sealed class CaptionsPane : UserControl
{
    private readonly SpeechController _speech;
    private readonly Button _toggle;
    private readonly TextBlock _status = Ui.Text("", "subtle");
    private readonly TextBlock _idle = Ui.Text("", "subtle", true);
    private readonly Button _resume;
    private readonly CaptionHistory _history;
    private readonly TranslationCredit _credit = new()
    {
        HorizontalAlignment = HorizontalAlignment.Left,
        Padding = new Thickness(2, 1)
    };
    private readonly Func<TranslationMode> _mode;

    static CaptionsPane()
    {
        PaddingProperty.OverrideDefaultValue<CaptionsPane>(new Thickness(10, 0, 6, 0));
        ClipToBoundsProperty.OverrideDefaultValue<CaptionsPane>(true);
    }

    internal CaptionsPane(SpeechController speech, Action toggle, DesktopActions desktop, Func<TranslationMode> mode)
    {
        _speech = speech;
        _mode = mode;
        _history = new CaptionHistory(speech, desktop) { FontSize = 13 };
        _history.ReviewChanged += () =>
        {
            if (!_history.Reviewing)
            {
                _speech.ResumeCaptions();
            }
            Update();
        };
        _toggle = ActionButton("", toggle);
        _resume = ActionButton("回到实时", _history.Resume);
        AutomationProperties.SetName(_resume, "回到实时字幕");
        _status.FontSize = 11;
        _status.FontWeight = FontWeight.SemiBold;
        _idle.TextAlignment = TextAlignment.Center;
        _idle.Margin = new Thickness(3, 0, 7, 0);
        _idle.TextTrimming = TextTrimming.CharacterEllipsis;
        Grid bar = Ui.Row("*,Auto,Auto", new Panel { Children = { _status, _credit } }, _resume, _toggle);
        Content = Ui.Rows("24,*", bar, new Panel { Children = { _idle, _history } });
        AttachedToVisualTree += (_, _) =>
        {
            _speech.Changed += Update;
            Update();
        };
        DetachedFromVisualTree += (_, _) => _speech.Changed -= Update;
    }

    private static Button ActionButton(string label, Action click)
    {
        Button button = Ui.Button(label, click, "link");
        button.Focusable = false;
        button.MinHeight = 24;
        button.FontSize = 12;
        button.Padding = new Thickness(3, 0);
        return button;
    }

    private void Update()
    {
        _toggle.Content = _speech.Installing ? "字幕设置" : _speech.Listening ? "关闭字幕"
            : _speech.Installed ? "开启字幕" : "安装字幕模型";
        _idle.IsVisible = !_speech.Listening;
        _history.IsVisible = _speech.Listening;
        if (!_speech.Listening)
        {
            _history.Reset();
            _credit.Show(false);
            _resume.IsVisible = false;
            _status.IsVisible = true;
            _status.Text = _speech.Installing ? $"正在安装 · {_speech.Percent}%"
                : _speech.Error != null ? "字幕已停止" : "字幕未开启";
            ToolTip.SetTip(_status, null);
            _idle.Text = _speech.Error ?? (_speech.Installing ? "正在下载并安装字幕模型…"
                : _speech.Installed ? "开启后在本机实时转写主播语音" : "安装本机语音模型后即可开启字幕");
            ToolTip.SetTip(_idle, _speech.Error);
            return;
        }

        _history.Display();
        TranslationMode mode = _mode();
        _credit.Show(mode == TranslationMode.Google && _history.HasTranslations);
        _status.IsVisible = !_credit.IsVisible;
        _status.Text = _history.Title(mode);
        ToolTip.SetTip(_status, _history.Hint(mode));
        _resume.IsVisible = _history.Reviewing;
    }
}
