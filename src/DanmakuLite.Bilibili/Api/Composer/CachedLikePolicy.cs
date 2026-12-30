namespace DanmakuLite.Bilibili.Api;

internal sealed record CachedLikePolicy(long RoomId, LikePolicy Policy, long Timestamp);
