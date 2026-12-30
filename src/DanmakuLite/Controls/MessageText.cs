using System.Windows.Automation;
using System.Windows.Documents;
using DanmakuLite.Presentation;
using DanmakuLite.ViewModels;

namespace DanmakuLite.Controls;

/// <summary>按消息类型与显示选项组合行内文本、徽章和图片。</summary>
public sealed class MessageText : TextBlock
{
    internal bool SenderOnly { get; init; }

    private static readonly FontFamily EmojiFont = new("Segoe UI Emoji");

    // 虚拟化容器重用时，普通文字弹幕可以沿用行内元素。显示选项或正文结构变化时重新生成。
    private Run? _bodyRun;
    private Run? _nicknameRun;
    private WealthBadge? _wealthBadge;
    private InlineUIContainer? _medalSlot;

    // 以首个徽章或首行文字的实际位置为准。多行 TextBlock 的基线可能在末行。
    internal double FirstLineCenter
    {
        get
        {
            if (Inlines.FirstInline is InlineUIContainer { Child: { } badge } && badge.RenderSize.Height > 0)
            {
                return badge.TranslatePoint(new Point(0, badge.RenderSize.Height / 2), this).Y;
            }

            if (IsArrangeValid && ActualHeight > 0)
            {
                Rect first = ContentStart.GetCharacterRect(LogicalDirection.Forward);
                if (!first.IsEmpty && first.Height > 0)
                {
                    return first.Y + first.Height / 2;
                }
            }
            return Math.Min(ActualHeight, FontFamily.LineSpacing * FontSize) / 2;
        }
    }

    private static DependencyProperty DisplayOption(string name, bool enabled = true) => DependencyProperty.Register(
        name, typeof(bool), typeof(MessageText), new PropertyMetadata(enabled, (sender, _) =>
            ((MessageText)sender).Rebuild()));

    /// <summary>标识 <see cref="ShowWealthLevel"/> 依赖属性。</summary>
    public static readonly DependencyProperty ShowWealthLevelProperty = DisplayOption(nameof(ShowWealthLevel), false);
    /// <summary>标识 <see cref="ShowRoomAdmin"/> 依赖属性。</summary>
    public static readonly DependencyProperty ShowRoomAdminProperty = DisplayOption(nameof(ShowRoomAdmin));
    /// <summary>标识 <see cref="ShowUserTitle"/> 依赖属性。</summary>
    public static readonly DependencyProperty ShowUserTitleProperty = DisplayOption(nameof(ShowUserTitle));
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

    /// <summary>是否显示房管标记。</summary>
    public bool ShowRoomAdmin
    {
        get => (bool)GetValue(ShowRoomAdminProperty);
        set => SetValue(ShowRoomAdminProperty, value);
    }

    /// <summary>是否显示头衔标志。</summary>
    public bool ShowUserTitle
    {
        get => (bool)GetValue(ShowUserTitleProperty);
        set => SetValue(ShowUserTitleProperty, value);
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
        DataContextChanged += (_, _) =>
        {
            if (DataContext is not ChatLine line || !TryUpdateChat(line))
            {
                Rebuild();
            }
        };
    }

    private bool IsPlainChat(ChatLine line) =>
        line.Kind == MessageKind.Chat && !line.IsAnchor && line.Event != LiveEventKind.Mirror
        && !(ShowRoomAdmin && line.IsRoomAdmin) && (!ShowUserTitle || line.Title == null)
        && line.Translation == null && (!ShowEmoticons || line.Emoticons is not { Count: > 0 });

    private bool TryUpdateChat(ChatLine line)
    {
        if (_bodyRun == null || !IsPlainChat(line))
        {
            return false;
        }

        FanMedal? medal = ShowMedals ? line.Medal : null;
        if ((medal != null) != (_medalSlot != null)
            || (ShowWealthLevel && line.WealthLevel > 0) != (_wealthBadge != null)
            || (ShowNickname && line.Nickname.Length > 0) != (_nicknameRun != null))
        {
            return false;
        }

        if (medal != null && _medalSlot != null
            && (_medalSlot.Child is not MedalBadge badge || !badge.TryUpdate(medal)))
        {
            _medalSlot.Child = new MedalBadge(medal, ShowMedalLevel, ShowGuardIcon);
        }

        _wealthBadge?.SetWealthLevel(line.WealthLevel);
        if (_nicknameRun != null)
        {
            _nicknameRun.Text = line.Nickname;
        }

        _bodyRun.Text = ShowNickname ? line.Text : line.TextWithoutNames;
        return true;
    }

    private void Rebuild()
    {
        _bodyRun = _nicknameRun = null;
        _medalSlot = null;
        _wealthBadge = null;
        Inlines.Clear();
        ToolTip = null;
        if (DataContext is not ChatLine line)
        {
            return;
        }

        FanMedal? medal = ShowMedals ? line.Medal : null;
        bool anchor = line.IsAnchor;
        bool wealth = ShowWealthLevel && line.WealthLevel > 0;
        bool admin = ShowRoomAdmin && line.IsRoomAdmin;
        ChatTitle? title = ShowUserTitle ? line.Title : null;
        string nickname = ShowNickname ? line.Nickname : "";

        // SC 正文由模板单独显示，隐藏空的标题文字以免留下空行。
        bool hideHeader = line.Kind == MessageKind.SuperChat
            && nickname.Length == 0 && medal == null && !anchor && !wealth && !admin && title == null;
        Visibility = hideHeader ? Visibility.Collapsed : Visibility.Visible;
        if (hideHeader)
        {
            return;
        }

        AddBadges(line, medal, anchor, wealth, admin, title);
        if (nickname.Length != 0)
        {
            AddNickname(nickname, line.Kind);
        }
        else if (line.IsEntrance)
        {
            Inlines.Add(new Run(anchor ? "进入了直播间" : "有观众进入了直播间"));
            return;
        }

        if (SenderOnly)
        {
            return;
        }

        switch (line.Kind)
        {
            case MessageKind.SuperChat:
                return;
            case MessageKind.Gift:
                Inlines.Add(new Run(line.Text) { FontWeight = FontWeights.SemiBold });
                return;
            default:
                AddMessage(line, ShowNickname ? line.Text : line.TextWithoutNames);
                return;
        }
    }

    private void AddBadges(ChatLine line, FanMedal? medal, bool anchor, bool wealth, bool admin, ChatTitle? title)
    {
        if (line.Kind == MessageKind.Interaction)
        {
            AddInline(MessageBadge.Event(line.EventLabel, line.Event));
        }

        if (wealth)
        {
            _wealthBadge = MessageBadge.Wealth(line.WealthLevel);
            AddInline(_wealthBadge);
        }

        if (medal != null)
        {
            _medalSlot = AddInline(new MedalBadge(medal, ShowMedalLevel, ShowGuardIcon));
        }

        if (anchor)
        {
            AddInline(MessageBadge.Anchor());
        }

        if (admin)
        {
            AddInline(MessageBadge.RoomAdmin());
        }
        if (title != null)
        {
            AddInline(new TitleBadge(title));
        }

        if (line.Kind == MessageKind.Gift && ShowGiftIcon)
        {
            AddGiftIcon(line);
        }

        if (line.Event == LiveEventKind.Mirror)
        {
            Run source = new("跨房  ") { FontWeight = FontWeights.SemiBold };
            source.SetResourceReference(ForegroundProperty, "Mint");
            Inlines.Add(source);
        }
    }

    private void AddGiftIcon(ChatLine line)
    {
        if (line.GiftIconUrl is not { } url)
        {
            Inlines.Add(new Run("🎁 ") { FontFamily = EmojiFont });
            return;
        }

        EmoticonImage icon = new()
        {
            Url = url,
            AnimationUrl = line.GiftAnimationUrl,
            Label = "🎁",
            Width = 20,
            Height = 20,
            Margin = new Thickness(0, 0, 4, 0),
            FallbackFontSize = 14
        };
        AutomationProperties.SetName(icon, line.Text);
        AddInline(icon);
    }

    private void AddNickname(string text, MessageKind kind)
    {
        Run nickname = new(text) { FontWeight = FontWeights.SemiBold };
        if (kind == MessageKind.Chat)
        {
            nickname.SetResourceReference(ForegroundProperty, "Muted");
        }

        _nicknameRun = nickname;
        if (kind == MessageKind.Chat && Inlines.LastInline is InlineUIContainer)
        {
            // 独立排版昵称，保留整行都放不下时的自动折行。
            AddInline(new TextBlock(nickname) { TextWrapping = TextWrapping.Wrap });
        }
        else
        {
            Inlines.Add(nickname);
        }
        if (kind == MessageKind.Gift)
        {
            Run verb = new(" 送出 ");
            verb.SetResourceReference(ForegroundProperty, "Ink");
            Inlines.Add(verb);
        }
        else if (!SenderOnly && kind is MessageKind.Chat or MessageKind.Interaction)
        {
            Inlines.Add(new Run("  "));
        }
    }

    private void AddMessage(ChatLine line, string text)
    {
        // 正文、表情替换和译文提示共用同一份文本，避免恢复已隐藏的姓名。
        if (line.Translation == null || line.ShowOriginal)
        {
            if (ShowEmoticons && line.Emoticons is { Count: > 0 } emotes)
            {
                AddEmoticons(text, emotes);
            }
            else
            {
                Run body = new(text);
                Inlines.Add(body);
                if (IsPlainChat(line))
                {
                    _bodyRun = body;
                }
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
            ToolTip = text;
        }

        AddInline(new TranslationMark { Margin = new Thickness(0, 0, 4, 0) });
        Inlines.Add(new Run(line.Translation));
    }

    private InlineUIContainer AddInline(UIElement element)
    {
        InlineUIContainer inline = new(element) { BaselineAlignment = BaselineAlignment.Center };
        Inlines.Add(inline);
        return inline;
    }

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
            AutomationProperties.SetName(image, match.Label);
            AddInline(image);
            offset = next + match.Label.Length;
        }
        if (offset < text.Length)
        {
            Inlines.Add(new Run(text[offset..]));
        }
    }
}
