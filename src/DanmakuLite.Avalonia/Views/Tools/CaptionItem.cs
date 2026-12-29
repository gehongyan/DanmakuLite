using DanmakuLite.Desktop.Shell;
using DanmakuLite.Services.Captions;

namespace DanmakuLite.Desktop.Views.Tools;

internal sealed class CaptionItem : UserControl
{
    private readonly TextBlock _original = Ui.Text("", wrap: true);
    private readonly TextBlock _translation = Ui.Text("", wrap: true);
    private readonly Grid _translated;
    private readonly SpeechController _speech;

    static CaptionItem()
    {
        MarginProperty.OverrideDefaultValue<CaptionItem>(new Thickness(0, 3, 6, 4));
    }

    internal CaptionItem(SpeechController speech, DesktopActions desktop)
    {
        _speech = speech;
        _original.LineHeight = _translation.LineHeight = 19;
        Grid mark = Ui.TranslationMark();
        mark.VerticalAlignment = VerticalAlignment.Top;
        mark.Margin = new Thickness(0, 2, 5, 0);
        _translated = Ui.Row("Auto,*", mark, _translation);
        _translated.Margin = new Thickness(0, 2, 0, 1);
        Content = Ui.Stack(0, _original, _translated);
        Ui.AttachMenu(this, () =>
        [
            Ui.Menu("复制字幕", () => desktop.Copy(_original.Text ?? ""), "\uE8C8")
        ]);
        DataContextChanged += (_, _) => Refresh();
        AttachedToVisualTree += (_, _) =>
        {
            speech.Changed += Refresh;
            Refresh();
        };
        DetachedFromVisualTree += (_, _) => speech.Changed -= Refresh;
    }

    private void Refresh()
    {
        if (DataContext is not CaptionLine line)
        {
            return;
        }
        _original.Text = line.Text;
        _original.Classes.Set("mint", line.Id == null);
        // 仅实时可见的译文只给最后一句，不转存到回看集合或其他行。
        string? live = line.Id != null && _speech.CaptionLines.Count > 0 && line.Id == _speech.CaptionLines[^1].Id
            ? _speech.LiveOnlyTranslation : null;
        _translation.Text = live ?? line.Translation;
        _translated.IsVisible = !string.IsNullOrEmpty(_translation.Text);
    }
}
