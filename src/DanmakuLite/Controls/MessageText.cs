using System.Windows.Documents;
using DanmakuLite.ViewModels;

namespace DanmakuLite.Controls;

/// <summary>按消息类型与显示选项组合行内文本、徽章和图片。</summary>
public sealed class MessageText : TextBlock
{
    private static DependencyProperty DisplayOption(string name, bool enabled = true) => DependencyProperty.Register(
        name, typeof(bool), typeof(MessageText), new PropertyMetadata(enabled, (sender, _) =>
            ((MessageText)sender).Rebuild()));

    /// <summary>标识 <see cref="ShowWealthLevel"/> 依赖属性。</summary>
    public static readonly DependencyProperty ShowWealthLevelProperty = DisplayOption(nameof(ShowWealthLevel), false);
    /// <summary>标识 <see cref="ShowMedals"/> 依赖属性。</summary>
    public static readonly DependencyProperty ShowMedalsProperty = DisplayOption(nameof(ShowMedals));
    /// <summary>标识 <see cref="ShowNickname"/> 依赖属性。</summary>
    public static readonly DependencyProperty ShowNicknameProperty = DisplayOption(nameof(ShowNickname));
    /// <summary>标识 <see cref="ShowMedalLevel"/> 依赖属性。</summary>
    public static readonly DependencyProperty ShowMedalLevelProperty = DisplayOption(nameof(ShowMedalLevel));
    /// <summary>标识 <see cref="ShowGuardIcon"/> 依赖属性。</summary>
    public static readonly DependencyProperty ShowGuardIconProperty = DisplayOption(nameof(ShowGuardIcon));
    /// <summary>标识 <see cref="ShowEmoticons"/> 依赖属性。</summary>
    public static readonly DependencyProperty ShowEmoticonsProperty = DisplayOption(nameof(ShowEmoticons));
    /// <summary>标识 <see cref="ShowGiftIcon"/> 依赖属性。</summary>
    public static readonly DependencyProperty ShowGiftIconProperty = DisplayOption(nameof(ShowGiftIcon));

    /// <summary>是否显示用户消费等级。</summary>
    public bool ShowWealthLevel
    {
        get => (bool)GetValue(ShowWealthLevelProperty);
        set => SetValue(ShowWealthLevelProperty, value);
    }

    /// <summary>是否显示粉丝团灯牌。</summary>
    public bool ShowMedals
    {
        get => (bool)GetValue(ShowMedalsProperty);
        set => SetValue(ShowMedalsProperty, value);
    }

    /// <summary>是否显示发言人昵称。</summary>
    public bool ShowNickname
    {
        get => (bool)GetValue(ShowNicknameProperty);
        set => SetValue(ShowNicknameProperty, value);
    }

    /// <summary>显示灯牌时是否附带等级。</summary>
    public bool ShowMedalLevel
    {
        get => (bool)GetValue(ShowMedalLevelProperty);
        set => SetValue(ShowMedalLevelProperty, value);
    }

    /// <summary>是否显示大航海图标。</summary>
    public bool ShowGuardIcon
    {
        get => (bool)GetValue(ShowGuardIconProperty);
        set => SetValue(ShowGuardIconProperty, value);
    }

    /// <summary>是否渲染弹幕中的表情图片。</summary>
    public bool ShowEmoticons
    {
        get => (bool)GetValue(ShowEmoticonsProperty);
        set => SetValue(ShowEmoticonsProperty, value);
    }

    /// <summary>是否显示礼物图片。</summary>
    public bool ShowGiftIcon
    {
        get => (bool)GetValue(ShowGiftIconProperty);
        set => SetValue(ShowGiftIconProperty, value);
    }

    /// <summary>标识 <see cref="Translation"/> 依赖属性。</summary>
    public static readonly DependencyProperty TranslationProperty = DependencyProperty.Register(
        nameof(Translation), typeof(string), typeof(MessageText),
        new PropertyMetadata(null, (sender, _) => ((MessageText)sender).Rebuild()));

    /// <summary>当前消息的译文，未翻译时为空。</summary>
    public string? Translation
    {
        get => (string?)GetValue(TranslationProperty);
        set => SetValue(TranslationProperty, value);
    }

    /// <summary>创建可随数据上下文变化重建内容的消息行。</summary>
    public MessageText()
    {
        TextWrapping = TextWrapping.Wrap;
        DataContextChanged += (_, _) => Rebuild();
    }

    private void Rebuild()
    {
        Inlines.Clear();
        ToolTip = null;
        if (DataContext is not ChatLine line)
        {
            return;
        }

        FanMedal? medal = ShowMedals ? line.Medal : null;
        bool anchor = line.IsAnchor;
        bool wealth = ShowWealthLevel && line.WealthLevel > 0;
        // SC 正文由模板单独显示，隐藏空的标题文字以免留下空行。
        Visibility = line.Kind == MessageKind.SuperChat && !ShowNickname && medal == null && !anchor && !wealth
            ? Visibility.Collapsed : Visibility.Visible;
        if (Visibility == Visibility.Collapsed)
        {
            return;
        }

        if (anchor)
        {
            AddBadge(MessageBadge.Anchor());
        }

        if (line.Kind == MessageKind.Interaction)
        {
            AddBadge(MessageBadge.Event(line.EventLabel, line.Event));
        }

        if (wealth)
        {
            AddBadge(MessageBadge.Wealth(line.WealthLevel));
        }

        if (medal != null)
        {
            AddBadge(new MedalBadge(medal, ShowMedalLevel, ShowGuardIcon));
        }

        if (line.Kind == MessageKind.Gift && ShowGiftIcon)
        {
            if (line.GiftIconUrl is { } url)
            {
                EmoticonImage icon = new()
                {
                    Url = url,
                    Label = "🎁",
                    Width = 20,
                    Height = 20,
                    Margin = new Thickness(0, 0, 4, 0),
                    FallbackFontSize = 14
                };
                System.Windows.Automation.AutomationProperties.SetName(icon, line.Text);
                AddBadge(icon);
            }
            else
            {
                Inlines.Add(new Run("🎁 ") { FontFamily = new FontFamily("Segoe UI Emoji") });
            }
        }
        if (line.Event == LiveEventKind.Mirror)
        {
            Run source = new("跨房  ") { FontWeight = FontWeights.SemiBold };
            source.SetResourceReference(ForegroundProperty, "Mint");
            Inlines.Add(source);
        }
        if (ShowNickname && line.Nickname.Length != 0)
        {
            Run nickname = new(line.Nickname) { FontWeight = FontWeights.SemiBold };
            if (line.Kind == MessageKind.Chat)
            {
                nickname.SetResourceReference(ForegroundProperty, "Muted");
            }

            Inlines.Add(nickname);
            if (line.Kind == MessageKind.Gift)
            {
                Run verb = new(" 送出 ");
                verb.SetResourceReference(ForegroundProperty, "Ink");
                Inlines.Add(verb);
            }
            else if (line.Kind is MessageKind.Chat or MessageKind.Interaction)
            {
                Inlines.Add(new Run("  "));
            }
        }
        if (line.IsEntrance && (!ShowNickname || line.Nickname.Length == 0))
        {
            Inlines.Add(new Run(anchor ? "进入了直播间" : "有观众进入了直播间"));
            return;
        }
        if (line.Kind == MessageKind.SuperChat)
        {
            return;
        }

        if (line.Kind == MessageKind.Gift)
        {
            Inlines.Add(new Run(line.Text) { FontWeight = FontWeights.SemiBold });
            return;
        }
        if (line.Translation == null || line.ShowOriginal)
        {
            if (!ShowEmoticons || line.Emoticons is not { Count: > 0 } emotes)
            {
                Inlines.Add(new Run(ShowNickname ? line.Text : line.TextWithoutNames));
            }
            else
            {
                AddEmoticons(line.Text, emotes);
            }
        }
        if (line.Translation == null)
        {
            return;
        }

        if (line.ShowOriginal)
        {
            Inlines.Add(new LineBreak());
        }
        else
        {
            ToolTip = line.Text;
        }

        TranslationMark mark = new()
        { Margin = new Thickness(0, 0, 4, 0) };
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
            foreach (ChatEmoticon emote in emotes)
            {
                if (emote.Label.Length == 0)
                {
                    continue;
                }

                int index = text.IndexOf(emote.Label, offset, StringComparison.Ordinal);
                if (index < 0 || index >= next)
                {
                    continue;
                }

                next = index;
                match = emote;
            }
            if (match == null)
            {
                break;
            }

            if (next > offset)
            {
                Inlines.Add(new Run(text[offset..next]));
            }

            bool single = text == match.Label;
            EmoticonImage image = new()
            {
                Label = match.Label,
                Url = match.Url,
                FitImageWidth = true,
                MaxWidth = single ? 88 : 62,
                Height = single ? 32 : 22,
                Margin = new Thickness(1, 0, 1, 0)
            };
            image.EnablePreview();
            System.Windows.Automation.AutomationProperties.SetName(image, match.Label);
            Inlines.Add(new InlineUIContainer(image) { BaselineAlignment = BaselineAlignment.Center });
            offset = next + match.Label.Length;
        }
        if (offset < text.Length)
        {
            Inlines.Add(new Run(text[offset..]));
        }
    }
}
