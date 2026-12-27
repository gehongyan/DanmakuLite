namespace DanmakuLite.Services;

internal readonly record struct RoomConnectionStatus(RoomConnectionState State, int RetrySeconds = 0);
