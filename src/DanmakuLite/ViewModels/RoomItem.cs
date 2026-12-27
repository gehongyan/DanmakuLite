namespace DanmakuLite.ViewModels;

/// <summary>选房列表中一个直播间的显示状态。</summary>
/// <param name="Room">直播间信息。</param>
/// <param name="Favorite">是否在所属分组内置顶。</param>
/// <param name="IsCurrent">是否为当前连接的房间。</param>
public sealed record RoomItem(Room Room, bool Favorite, bool IsCurrent)
{
    /// <summary>直播中的标题和房间号，未开播或缺少标题时只显示房间号。</summary>
    public string Description => string.IsNullOrWhiteSpace(Room.Title) || !Room.IsLive
        ? $"房间 {Room.RoomId}" : $"{Room.Title} · {Room.RoomId}";
    /// <summary>当前房间标记或开播状态。</summary>
    public string LiveLabel => IsCurrent ? "当前" : Room.IsLive ? "直播中" : "未开播";
    /// <summary>表示组内置顶状态的星形符号。</summary>
    public string Star => Favorite ? "★" : "☆";
    /// <summary>切换组内置顶状态的操作提示。</summary>
    public string StarHint => Favorite ? "取消置顶" : "置顶到同组前面";
}
