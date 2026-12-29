using Avalonia.Controls.Templates;
using DanmakuLite.Desktop.Shell;
using DanmakuLite.Services.Captions;

namespace DanmakuLite.Desktop.Views.Tools;

internal sealed class CaptionsPane : UserControl
{
    private readonly SpeechController _speech;
    private readonly ListBox _lines = new();
    private readonly Button _toggle;
    private readonly TextBlock _hint = Ui.Text("", "subtle", true);
    private readonly TextBlock _liveOnly = Ui.Text("", "mint", true);
    private readonly Button _resume;
    private readonly TranslationCredit _credit = new();
    private readonly Func<bool>? _google;
    private bool _follow = true;
    private bool _scheduled;

    static CaptionsPane()
    {
        PaddingProperty.OverrideDefaultValue<CaptionsPane>(new Thickness(9, 0, 6, 5));
    }

    internal CaptionsPane(SpeechController speech, Action toggle, DesktopActions desktop, Func<bool>? google = null)
    {
        _speech = speech;
        _google = google;
        _toggle = Ui.Button("", toggle, "link");
        _resume = Ui.Button("最新", () =>
        {
            _follow = true;
            Update();
        }, "soft");
        Grid bar = Ui.Row("*,Auto,Auto", _hint, _resume, _toggle);
        _lines.ItemsSource = speech.CaptionLines;
        _lines.ItemTemplate = new FuncDataTemplate<CaptionLine>((_, _) =>
        {
            TextBlock text = Ui.Text("", null, true);
            TextBlock translation = Ui.Text("", "mint", true);
            StackPanel pair = Ui.Stack(2, text, translation);
            pair.Margin = new Thickness(1, 4);
            pair.DataContextChanged += (_, _) =>
            {
                if (pair.DataContext is CaptionLine line)
                {
                    text.Text = line.Text;
                    translation.Text = line.Translation;
                    translation.IsVisible = !string.IsNullOrEmpty(line.Translation);
                }
            };
            Ui.AttachMenu(pair, () =>
            [
                Ui.Menu("复制字幕", () => desktop.Copy(text.Text ?? ""), "\uE8C8")
            ]);
            return pair;
        }, supportsRecycling: true);
        _lines.AddHandler(ScrollViewer.ScrollChangedEvent, Scrolled);
        Content = Ui.Rows("Auto,*,Auto,Auto", bar, _lines, _liveOnly, _credit);
        AttachedToVisualTree += (_, _) =>
        {
            _speech.Changed += Update;
            Update();
        };
        DetachedFromVisualTree += (_, _) => _speech.Changed -= Update;
    }

    private void Scrolled(object? sender, ScrollChangedEventArgs e)
    {
        if (e.Source is ScrollViewer scroll && e.OffsetDelta.Y != 0 && e.ExtentDelta.Y == 0)
        {
            _follow = scroll.Extent.Height - scroll.Viewport.Height - scroll.Offset.Y < 1;
            _resume.IsVisible = !_follow;
        }
    }

    private void Update()
    {
        _toggle.Content = _speech.Listening ? "停止字幕" : "开启字幕";
        _hint.Text = _speech.Error ?? (_speech.Listening ? "实时字幕" : "字幕未开启");
        _liveOnly.IsVisible = !string.IsNullOrEmpty(_speech.LiveOnlyTranslation);
        _liveOnly.Text = _speech.LiveOnlyTranslation;
        _credit.Show(_google?.Invoke() == true && (_liveOnly.IsVisible
            || _speech.CaptionLines.Any(line => !string.IsNullOrEmpty(line.Translation))));
        _resume.IsVisible = !_follow;
        if (_follow && !_scheduled && _lines.ItemCount > 0)
        {
            _scheduled = true;
            Dispatcher.UIThread.Post(() =>
            {
                _scheduled = false;
                if (_follow && IsEffectivelyVisible && _lines.ItemCount > 0)
                {
                    _lines.ScrollIntoView(_lines.ItemCount - 1);
                }
            }, DispatcherPriority.Loaded);
        }
    }
}
