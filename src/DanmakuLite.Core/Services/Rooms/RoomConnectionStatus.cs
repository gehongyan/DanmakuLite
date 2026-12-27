namespace DanmakuLite.Services.Rooms;

internal readonly record struct RoomConnectionStatus(RoomConnectionState State, int RetrySeconds = 0);
