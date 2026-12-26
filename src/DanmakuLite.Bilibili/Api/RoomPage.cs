namespace DanmakuLite.Bilibili.Api;

public sealed record RoomPage(IReadOnlyList<Room> Items, bool HasMore, int? LiveCount = null);
