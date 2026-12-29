using Avalonia.Media.TextFormatting;
using DanmakuLite.Desktop.Controls.Images;

namespace DanmakuLite.Desktop.Rendering;

/// <summary>把消息拆成可换行的文字、灯牌和表情。昵称始终使用未截断的原文。</summary>
internal static class MessageContent
{
    internal static MessageParagraph Compose(ChatLine line, FeedTypography font, ImageCache images, Action repaint)
    {
        MessageParagraph main = new(font.Body);
        ChatViewModel show = font.Display;
        if (show.ShowTime && line.Kind == MessageKind.SuperChat)
        {
            main.Add(line.Time + " ", font.Meta);
        }
        if (line.IsAnchor)
        {
            main.Add(new BadgeRun(font, "主播", 11, font.Colors.OnMint, font.Colors.Mint));
        }
        if (line.Kind == MessageKind.Interaction)
        {
            bool guard = line.Event is LiveEventKind.Guard or LiveEventKind.GuardRenew or LiveEventKind.GuardEntry;
            main.Add(new BadgeRun(font, line.EventLabel, 11, guard ? font.Colors.Gold : font.Colors.Mint,
                guard ? font.Colors.GoldPanel : font.Colors.AccentPanel));
        }
        AddBadges(main, line.WealthLevel, line.Medal, font, images, repaint);
        if (line.Kind == MessageKind.Gift && show.ShowGiftIcon)
        {
            if (line.GiftIconUrl is { } url)
            {
                main.Add(new EmoteRun(images, url, "🎁", font, 20, repaint, fallbackSize: 14, title: line.Text));
            }
            else
            {
                main.Add(new GiftRun(font));
            }
        }
        if (line.Event == LiveEventKind.Mirror)
        {
            main.Add("跨房  ", font.Gift);
        }

        if (show.ShowNickname && !string.IsNullOrWhiteSpace(line.Nickname))
        {
            TextRunProperties sender = line.Kind switch
            {
                MessageKind.Chat => font.Nick,
                MessageKind.Gift => font.Gift,
                MessageKind.SuperChat => font.Value,
                _ => font.Sender
            };
            main.Add(line.Nickname, sender);
            if (line.Kind == MessageKind.Gift)
            {
                main.Add("\u00A0送出\u00A0");
            }
            else if (line.Kind != MessageKind.SuperChat)
            {
                main.Add("\u00A0\u00A0");
            }
        }
        else if (line.IsEntrance)
        {
            main.Add(line.IsAnchor ? "进入了直播间" : "有观众进入了直播间");
            return main;
        }

        if (line.Kind == MessageKind.Gift)
        {
            main.Add(line.Text, font.Gift);
        }
        else if (line.Kind != MessageKind.SuperChat)
        {
            if (line.Translation == null || line.ShowOriginal)
            {
                string text = show.ShowNickname ? line.Text : line.TextWithoutNames;
                AddText(main, text, line.Emoticons, font, images, repaint);
            }
            if (line.Translation != null)
            {
                if (line.ShowOriginal)
                {
                    main.Add("\n");
                }
                main.Add(new TranslationRun(font));
                main.Add(line.Translation);
            }
        }
        return main;
    }

    internal static void AddBadges(MessageParagraph paragraph, int wealth, FanMedal? medal, FeedTypography font,
        ImageCache images, Action repaint)
    {
        if (font.Display.ShowWealthLevel && wealth > 0)
        {
            paragraph.Add(new BadgeRun(font, $"Lv.{wealth}", 11,
                font.Colors.Gold, font.Colors.GoldPanel, font.Colors.GoldLine));
        }
        if (font.Display.ShowMedals && medal != null)
        {
            paragraph.Add(new BadgeRun(medal, font, images, repaint));
        }
    }

    private static void AddText(MessageParagraph paragraph, string text, IReadOnlyList<ChatEmoticon>? icons,
        FeedTypography font, ImageCache images, Action repaint)
    {
        if (!font.Display.ShowEmoticons || icons is not { Count: > 0 })
        {
            paragraph.Add(text);
            return;
        }

        int offset = 0;
        // 独立大表情和文字内嵌表情共用替代文字。限制一行的图片请求数。
        for (int i = 0; i < 24 && offset < text.Length; i++)
        {
            ChatEmoticon? next = null;
            int first = text.Length;
            foreach (ChatEmoticon icon in icons)
            {
                if (icon.Label.Length == 0)
                {
                    continue;
                }
                int index = text.IndexOf(icon.Label, offset, StringComparison.Ordinal);
                if (index >= 0 && index < first)
                {
                    first = index;
                    next = icon;
                }
            }
            if (next == null)
            {
                break;
            }
            if (first != offset)
            {
                paragraph.Add(text[offset..first]);
            }
            double side = text.Length == next.Label.Length ? 32 : 22;
            paragraph.Add(new EmoteRun(images, next.Url, next.Label, font, side, repaint));
            offset = first + next.Label.Length;
        }
        if (offset < text.Length)
        {
            paragraph.Add(text[offset..]);
        }
    }
}
