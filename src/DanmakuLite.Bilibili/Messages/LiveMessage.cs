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
    public FanMedal? Medal { get; init; }
    public string? BoxName { get; init; }
    public decimal? BoxUnitPrice { get; init; }
}
