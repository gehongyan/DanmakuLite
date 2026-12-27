namespace DanmakuLite.Bilibili.Messages;

public sealed record LiveMessage(
    MessageKind Kind,
    string Nickname,
    string Text,
    DateTimeOffset SentAt,
    string? Id = null,
    int Count = 1,
    decimal Price = 0,
    long UserId = 0)
{
    public IReadOnlyList<ChatEmoticon>? Emoticons { get; init; }
    public bool IsAnonymous { get; init; }
    public int WealthLevel { get; init; }
    // 当前房间的身份，与佩戴的粉丝牌所属房间无关。1 总督，2 提督，3 舰长。
    public int GuardLevel { get; init; }
    public FanMedal? Medal { get; init; }
    public LiveEventKind? Event { get; init; }
    public IReadOnlyList<RankEntry>? Ranking { get; init; }
    public string? TextWithoutNames { get; init; }
    public string? RoomTitle { get; init; }
    public string? RoomArea { get; init; }
    public LiveEventKind? Category => Event ?? Kind switch
    {
        MessageKind.Chat => LiveEventKind.Chat,
        MessageKind.Gift => LiveEventKind.Gift,
        MessageKind.SuperChat => LiveEventKind.SuperChat,
        _ => null
    };
    public string? GiftIconUrl { get; init; }
    public string? BoxName { get; init; }
    public decimal? BoxUnitPrice { get; init; }
}
