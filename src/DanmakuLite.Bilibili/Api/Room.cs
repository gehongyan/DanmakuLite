namespace DanmakuLite.Bilibili.Api;

public sealed record Room(long RoomId, long UserId, string Name, string Title, bool IsLive, string? Avatar)
{
    public string Area { get; init; } = "";
}
