namespace DanmakuLite.ViewModels;

public sealed record RoomItem(Room Room, bool Favorite, bool IsCurrent)
{
    public string Description => string.IsNullOrWhiteSpace(Room.Title) || !Room.IsLive
        ? $"房间 {Room.RoomId}" : $"{Room.Title} · {Room.RoomId}";
    public string LiveLabel => IsCurrent ? "当前" : Room.IsLive ? "直播中" : "未开播";
    public string Star => Favorite ? "★" : "☆";
    public string StarHint => Favorite ? "取消置顶" : "置顶到同组前面";
}
