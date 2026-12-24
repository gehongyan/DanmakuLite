using System.Windows.Documents;
using DanmakuLite.ViewModels;

namespace DanmakuLite.Controls;

public sealed class MessageText : TextBlock
{
    public static readonly DependencyProperty ShowMedalsProperty = DependencyProperty.Register(
        nameof(ShowMedals), typeof(bool), typeof(MessageText),
        new PropertyMetadata(true, (sender, _) => ((MessageText)sender).Rebuild()));

    public bool ShowMedals
    {
        get => (bool)GetValue(ShowMedalsProperty);
        set => SetValue(ShowMedalsProperty, value);
    }

    public static readonly DependencyProperty TranslationProperty = DependencyProperty.Register(
        nameof(Translation), typeof(string), typeof(MessageText),
        new PropertyMetadata(null, (sender, _) => ((MessageText)sender).Rebuild()));

    public string? Translation
    {
        get => (string?)GetValue(TranslationProperty);
        set => SetValue(TranslationProperty, value);
    }

    public MessageText()
    {
        TextWrapping = TextWrapping.Wrap;
        DataContextChanged += (_, _) => Rebuild();
    }

    private void Rebuild()
    {
        Inlines.Clear();
        ToolTip = null;
        if (DataContext is not ChatLine line) return;
        if (ShowMedals && line.Medal != null)
            Inlines.Add(new InlineUIContainer(new MedalBadge(line.Medal)) { BaselineAlignment = BaselineAlignment.Center });
        if (line.Kind == MessageKind.Gift)
            Inlines.Add(new Run("🎁 ") { FontFamily = new FontFamily("Segoe UI Emoji") });
        var nickname = new Run(line.Nickname) { FontWeight = FontWeights.SemiBold };
        if (line.Kind == MessageKind.Chat) nickname.SetResourceReference(ForegroundProperty, "Muted");
        Inlines.Add(nickname);
        if (line.Kind == MessageKind.SuperChat) return;
        if (line.Kind == MessageKind.Gift)
        {
            var verb = new Run(" 送出 ");
            verb.SetResourceReference(ForegroundProperty, "Ink");
            Inlines.Add(verb);
            Inlines.Add(new Run(line.Text) { FontWeight = FontWeights.SemiBold });
            return;
        }
        Inlines.Add(new Run("  "));
        if (line.Translation == null || line.ShowOriginal)
        {
            if (line.Emoticons is not { Count: > 0 } emotes) Inlines.Add(new Run(line.Text));
            else AddEmoticons(line.Text, emotes);
        }
        if (line.Translation == null) return;
        if (line.ShowOriginal) Inlines.Add(new LineBreak());
        else ToolTip = line.Text;
        var mark = new TranslationMark { Margin = new Thickness(0, 0, 4, 0) };
        Inlines.Add(new InlineUIContainer(mark) { BaselineAlignment = BaselineAlignment.Center });
        Inlines.Add(new Run(line.Translation));
    }

    private void AddEmoticons(string text, IReadOnlyList<ChatEmoticon> emotes)
    {
        // 只替换平台给出了图片的短码。一个短码可能在同一条弹幕里出现多次。
        int offset = 0;
        for (int count = 0; offset < text.Length && count < 32; count++)
        {
            int next = text.Length;
            ChatEmoticon? match = null;
            foreach (var emote in emotes)
            {
                if (emote.Label.Length == 0) continue;
                int index = text.IndexOf(emote.Label, offset, StringComparison.Ordinal);
                if (index < 0 || index >= next) continue;
                next = index;
                match = emote;
            }
            if (match == null) break;
            if (next > offset) Inlines.Add(new Run(text[offset..next]));
            bool single = text == match.Label;
            var image = new EmoticonImage
            {
                Label = match.Label, Url = match.Url, FitImageWidth = true,
                MaxWidth = single ? 88 : 62, Height = single ? 32 : 22,
                Margin = new Thickness(1, 0, 1, 0)
            };
            image.EnablePreview();
            System.Windows.Automation.AutomationProperties.SetName(image, match.Label);
            Inlines.Add(new InlineUIContainer(image) { BaselineAlignment = BaselineAlignment.Center });
            offset = next + match.Label.Length;
        }
        if (offset < text.Length) Inlines.Add(new Run(text[offset..]));
    }
}
