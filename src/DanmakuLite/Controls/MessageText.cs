using System.Windows.Documents;
using DanmakuLite.ViewModels;

namespace DanmakuLite.Controls;

public sealed class MessageText : TextBlock
{
    private static DependencyProperty DisplayOption(string name, bool enabled = true) => DependencyProperty.Register(
        name, typeof(bool), typeof(MessageText), new PropertyMetadata(enabled, (sender, _) => ((MessageText)sender).Rebuild()));

    public static readonly DependencyProperty ShowWealthLevelProperty = DisplayOption(nameof(ShowWealthLevel), false);
    public static readonly DependencyProperty ShowMedalsProperty = DisplayOption(nameof(ShowMedals));
    public static readonly DependencyProperty ShowNicknameProperty = DisplayOption(nameof(ShowNickname));
    public static readonly DependencyProperty ShowMedalLevelProperty = DisplayOption(nameof(ShowMedalLevel));
    public static readonly DependencyProperty ShowGuardIconProperty = DisplayOption(nameof(ShowGuardIcon));
    public static readonly DependencyProperty ShowEmoticonsProperty = DisplayOption(nameof(ShowEmoticons));
    public static readonly DependencyProperty ShowGiftIconProperty = DisplayOption(nameof(ShowGiftIcon));

    public bool ShowWealthLevel
    {
        get => (bool)GetValue(ShowWealthLevelProperty);
        set => SetValue(ShowWealthLevelProperty, value);
    }

    public bool ShowMedals
    {
        get => (bool)GetValue(ShowMedalsProperty);
        set => SetValue(ShowMedalsProperty, value);
    }

    public bool ShowNickname
    {
        get => (bool)GetValue(ShowNicknameProperty);
        set => SetValue(ShowNicknameProperty, value);
    }

    public bool ShowMedalLevel
    {
        get => (bool)GetValue(ShowMedalLevelProperty);
        set => SetValue(ShowMedalLevelProperty, value);
    }

    public bool ShowGuardIcon
    {
        get => (bool)GetValue(ShowGuardIconProperty);
        set => SetValue(ShowGuardIconProperty, value);
    }

    public bool ShowEmoticons
    {
        get => (bool)GetValue(ShowEmoticonsProperty);
        set => SetValue(ShowEmoticonsProperty, value);
    }

    public bool ShowGiftIcon
    {
        get => (bool)GetValue(ShowGiftIconProperty);
        set => SetValue(ShowGiftIconProperty, value);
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
        var medal = ShowMedals ? line.Medal : null;
        bool anchor = line.IsAnchor;
        bool wealth = ShowWealthLevel && line.WealthLevel > 0;
        // SC 正文由模板单独显示，隐藏空的标题文字以免留下空行。
        Visibility = line.Kind == MessageKind.SuperChat && !ShowNickname && medal == null && !anchor && !wealth
            ? Visibility.Collapsed : Visibility.Visible;
        if (Visibility == Visibility.Collapsed) return;
        if (anchor) AddBadge(MessageBadge.Anchor());
        if (line.Kind == MessageKind.Interaction)
            AddBadge(MessageBadge.Event(line.EventLabel, line.Event));
        if (wealth) AddBadge(MessageBadge.Wealth(line.WealthLevel));
        if (medal != null) AddBadge(new MedalBadge(medal, ShowMedalLevel, ShowGuardIcon));
        if (line.Kind == MessageKind.Gift && ShowGiftIcon)
        {
            if (line.GiftIconUrl is { } url)
            {
                var icon = new EmoticonImage
                {
                    Url = url, Label = "🎁", Width = 20, Height = 20,
                    Margin = new Thickness(0, 0, 4, 0), FallbackFontSize = 14
                };
                System.Windows.Automation.AutomationProperties.SetName(icon, line.Text);
                AddBadge(icon);
            }
            else Inlines.Add(new Run("🎁 ") { FontFamily = new FontFamily("Segoe UI Emoji") });
        }
        if (line.Event == LiveEventKind.Mirror)
        {
            var source = new Run("跨房  ") { FontWeight = FontWeights.SemiBold };
            source.SetResourceReference(ForegroundProperty, "Mint");
            Inlines.Add(source);
        }
        if (ShowNickname && line.Nickname.Length != 0)
        {
            var nickname = new Run(line.Nickname) { FontWeight = FontWeights.SemiBold };
            if (line.Kind == MessageKind.Chat) nickname.SetResourceReference(ForegroundProperty, "Muted");
            Inlines.Add(nickname);
            if (line.Kind == MessageKind.Gift)
            {
                var verb = new Run(" 送出 ");
                verb.SetResourceReference(ForegroundProperty, "Ink");
                Inlines.Add(verb);
            }
            else if (line.Kind is MessageKind.Chat or MessageKind.Interaction) Inlines.Add(new Run("  "));
        }
        if (line.IsEntrance && (!ShowNickname || line.Nickname.Length == 0))
        {
            Inlines.Add(new Run(anchor ? "进入了直播间" : "有观众进入了直播间"));
            return;
        }
        if (line.Kind == MessageKind.SuperChat) return;
        if (line.Kind == MessageKind.Gift)
        {
            Inlines.Add(new Run(line.Text) { FontWeight = FontWeights.SemiBold });
            return;
        }
        if (line.Translation == null || line.ShowOriginal)
        {
            if (!ShowEmoticons || line.Emoticons is not { Count: > 0 } emotes)
                Inlines.Add(new Run(ShowNickname ? line.Text : line.TextWithoutNames));
            else AddEmoticons(line.Text, emotes);
        }
        if (line.Translation == null) return;
        if (line.ShowOriginal) Inlines.Add(new LineBreak());
        else ToolTip = line.Text;
        var mark = new TranslationMark { Margin = new Thickness(0, 0, 4, 0) };
        Inlines.Add(new InlineUIContainer(mark) { BaselineAlignment = BaselineAlignment.Center });
        Inlines.Add(new Run(line.Translation));
    }

    private void AddBadge(UIElement badge) =>
        Inlines.Add(new InlineUIContainer(badge) { BaselineAlignment = BaselineAlignment.Center });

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
