using DanmakuLite.Desktop.Shell;
using DanmakuLite.Desktop.Views.Workspace;
using DanmakuLite.Services.Captions;

namespace DanmakuLite.Desktop.Views.Tools;

internal sealed class CaptionStrip : UserControl
{
    private readonly SpeechController _speech;
    private readonly TextBlock _line = Ui.Text("", null, true);
    private readonly TextBlock _translation = Ui.Text("", "mint", true);
    private readonly Button _behind;
    private readonly Button _expand;
    private readonly Grid _body;
    private readonly StackPanel _current;
    private readonly DesktopActions _desktop;
    private readonly ChatWorkspace _workspace;
    private readonly Action _toggle;
    private CaptionsPane? _history;
    internal bool ShowOriginal { get; set; }

    internal CaptionStrip(SpeechController speech, ChatWorkspace workspace, Action toggle, DesktopActions desktop)
    {
        _speech = speech;
        _workspace = workspace;
        _toggle = toggle;
        _desktop = desktop;
        _line.MaxLines = 3;
        _translation.MaxLines = 3;
        _behind = Ui.Button("", speech.ResumeCaptions, "link");
        _expand = Ui.Icon("\uE70E", "展开字幕记录", ToggleHistory);
        _current = Ui.Stack(1, _line, _translation);
        _body = Ui.Row("*,Auto,Auto", _current, _behind, _expand);
        Border strip = new() { Child = _body, Padding = new Thickness(12, 5, 6, 5) };
        strip.Bind(Border.BackgroundProperty, strip.GetResourceObservable("Input"));
        Content = strip;
        IsVisible = false;
        _line.PointerWheelChanged += (_, e) =>
        {
            speech.ScrollCaptions(Math.Sign(e.Delta.Y));
            e.Handled = true;
        };
        Ui.AttachMenu(this, Menu);
    }

    private IEnumerable<Control> Menu()
    {
        string text = _speech.Caption;
        if (!string.IsNullOrWhiteSpace(text))
        {
            yield return Ui.Menu("复制字幕", () => _desktop.Copy(text), "\uE8C8");
        }
        foreach (Control item in _workspace.Menu(FeedGroup.Captions))
        {
            yield return item;
        }
    }

    internal void Update(double size)
    {
        IsVisible = _speech.Listening && (_workspace.Tools & FeedGroup.Captions) == 0;
        if (!IsVisible)
        {
            if (_history != null)
            {
                ToggleHistory();
            }
            return;
        }
        _line.FontSize = size;
        _line.Text = _speech.TranslationOriginal;
        _translation.Text = _speech.Translation;
        _translation.IsVisible = !string.IsNullOrEmpty(_translation.Text);
        _line.IsVisible = ShowOriginal || !_translation.IsVisible;
        _behind.IsVisible = _speech.CaptionsBehind != 0;
        _behind.Content = $"最新 +{_speech.CaptionsBehind}";
    }

    private void ToggleHistory()
    {
        if (_history == null)
        {
            _history = new CaptionsPane(_speech, _toggle, _desktop) { Height = 128 };
            _body.Children[0] = _history;
            _expand.Content = Ui.Glyph("\uE70D");
            Ui.Hint(_expand, "收起字幕记录");
        }
        else
        {
            _history = null;
            _body.Children[0] = _current;
            _expand.Content = Ui.Glyph("\uE70E");
            Ui.Hint(_expand, "展开字幕记录");
        }
    }
}
