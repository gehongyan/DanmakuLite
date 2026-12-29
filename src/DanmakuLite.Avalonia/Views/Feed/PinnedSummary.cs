namespace DanmakuLite.Desktop.Views.Feed;

internal readonly record struct PinnedSummary(string Heading, string Body, string? Icon)
{
    internal static PinnedSummary Create(ChatLine line, ChatViewModel show)
    {
        List<string> labels = [];
        if (line.IsAnchor)
        {
            labels.Add("主播");
        }

        string? icon = null;
        bool named = show.ShowNickname && !string.IsNullOrWhiteSpace(line.Nickname);
        string text = show.ShowNickname ? line.Text : line.TextWithoutNames;
        switch (line.Kind)
        {
            case MessageKind.Gift:
                if (show.ShowGiftIcon)
                {
                    icon = line.GiftIconUrl;
                    labels.Add(icon == null ? "🎁 礼物" : "礼物");
                }
                if (show.ShowGiftCount)
                {
                    labels.Add(line.Count);
                }
                if (show.ShowGiftPrice && line.GiftPrice != null)
                {
                    labels.Add(line.GiftPrice);
                }
                if (show.ShowBlindBox && line.BoxSource != null)
                {
                    text += $" · {line.BoxSource}";
                    if (show.ShowGiftPrice && line.BoxPrice != null)
                    {
                        text += $" {line.BoxPrice}";
                    }
                }
                break;
            case MessageKind.SuperChat:
                if (show.ShowSuperChatLabel)
                {
                    labels.Add("SC");
                }
                if (show.ShowSuperChatPrice)
                {
                    labels.Add(line.Price);
                }
                break;
            case MessageKind.Interaction:
                labels.Add(line.EventLabel);
                if (line.IsEntrance && !named)
                {
                    text = line.IsAnchor ? "进入了直播间" : "有观众进入了直播间";
                }
                break;
            case MessageKind.Chat:
                if (line.Event == LiveEventKind.Mirror)
                {
                    labels.Add("跨房");
                }
                if (line.Translation != null && (show.ShowNickname || line.Text == line.TextWithoutNames))
                {
                    text = line.ShowOriginal ? $"{text}\n{line.Translation}" : line.Translation;
                }
                break;
        }

        if (show.ShowTime)
        {
            labels.Add(line.Time.TrimEnd());
        }
        if (named)
        {
            labels.Add(line.Nickname);
        }
        return new PinnedSummary(string.Join("  ", labels), text, icon);
    }
}
