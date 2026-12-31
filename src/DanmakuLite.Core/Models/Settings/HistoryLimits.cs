namespace DanmakuLite.Models.Settings;

internal static class HistoryLimits
{
    internal const int Default = MessageTimeline.DefaultCapacity;
    internal const string Hint = "当前房间所有面板共享。调低后立即清除超出的旧消息，置顶和独立保留的重要未读不受影响。";

    internal static IReadOnlyList<int> Choices { get; } = Array.AsReadOnly<int>([200, Default, 1000, 2000, 5000, 10000]);

    internal static string Label(int count) => $"{count:N0} 条";
}
