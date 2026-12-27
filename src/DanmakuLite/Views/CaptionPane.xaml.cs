using DanmakuLite.Translation;

namespace DanmakuLite.Views;

internal partial class CaptionPane : UserControl
{
    private SpeechController? _speech;
    private TranslationMode _mode;

    internal event Action? ToggleRequested;

    internal CaptionPane()
    {
        InitializeComponent();
        CaptionRows.ReviewChanged += ReviewChanged;
    }

    internal void Display(SpeechController speech, string actionLabel, TranslationMode mode)
    {
        if (_speech != speech) CaptionRows.Reset();
        _speech = speech;
        _mode = mode;
        ToggleAction.IsEnabled = true;
        ToggleAction.Content = speech.Installing ? "字幕设置" : actionLabel;
        if (!speech.Listening)
        {
            if (CaptionRows.Visibility == Visibility.Visible) CaptionRows.Reset();
            CaptionRows.Visibility = Resume.Visibility = GoogleBadge.Visibility = Visibility.Collapsed;
            Status.Visibility = IdleHint.Visibility = Visibility.Visible;
            Status.Text = speech.Installing ? $"正在安装 · {speech.Percent}%" : speech.Error != null ? "字幕已停止" : "字幕未开启";
            Status.ToolTip = null;
            IdleHint.Text = speech.Error ?? (speech.Installing ? "正在下载并安装字幕模型…" :
                speech.Installed ? "开启后在本机实时转写主播语音" : "安装本机语音模型后即可开启字幕");
            IdleHint.ToolTip = speech.Error;
            return;
        }

        IdleHint.Visibility = Visibility.Collapsed;
        CaptionRows.Visibility = Visibility.Visible;
        CaptionRows.Display(speech);
        bool google = mode == TranslationMode.Google && speech.CaptionLines.Any(line => line.Translation != null);
        GoogleBadge.Visibility = google ? Visibility.Visible : Visibility.Collapsed;
        Status.Visibility = google ? Visibility.Collapsed : Visibility.Visible;
        Status.ToolTip = speech.TranslationError ?? (mode == TranslationMode.Baidu
            ? TranslationWindow.BaiduCaptionNotice : "上滚回看字幕，下滚至底部恢复跟随");
        UpdateReview();
    }

    private void UpdateReview()
    {
        Resume.Visibility = CaptionRows.Reviewing ? Visibility.Visible : Visibility.Collapsed;
        Status.Text = _mode == TranslationMode.Baidu ? "百度 · 回看仅原文" : CaptionRows.Reviewing ? "字幕回看" : "实时字幕";
    }

    private void ReviewChanged()
    {
        UpdateReview();
        if (!CaptionRows.Reviewing) _speech?.ResumeCaptions();
    }

    private void ToggleClick(object sender, RoutedEventArgs e) => ToggleRequested?.Invoke();
    private void ResumeClick(object sender, RoutedEventArgs e) => CaptionRows.Resume();

    internal void Reset()
    {
        _speech = null;
        CaptionRows.Reset();
        CaptionRows.Visibility = IdleHint.Visibility = Resume.Visibility = GoogleBadge.Visibility = Visibility.Collapsed;
        ToggleAction.IsEnabled = false;
        ToggleAction.Content = null;
        Status.Text = IdleHint.Text = "";
        Status.ToolTip = IdleHint.ToolTip = null;
    }
}
