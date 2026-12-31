using DanmakuLite.Models.Layout;

namespace DanmakuLite.Models.Settings;

internal static class HistoryLimits
{
    private static readonly HistoryCategories Categories = new(
        Enum.GetValues<LiveEventKind>().Where(kind => LiveEventOptions.Feed(kind) != FeedGroup.None)
            .GroupBy(LiveEventOptions.Feed), LiveEventKind.Follow);

    internal const int Default = MessageTimeline.DefaultCapacity;
    internal const string Hint = "当前房间所有面板共享。调低后立即清除超出的旧消息，置顶和独立保留的重要未读不受影响。";

    internal static IReadOnlyList<int> Choices { get; } =
        Array.AsReadOnly<int>([200, Default, 1000, 2000, 5000, 10000]);

    internal static IReadOnlyList<int> Minimums { get; } = Array.AsReadOnly<int>([0, 20, 50, 100, 200]);

    internal static string Label(int count) => count == 0 ? "关闭" : $"{count:N0} 条";

    internal static int EffectiveMinimum(int limit, int minimum) => Math.Min(limit / Categories.Count, minimum);

    internal static string OptionLabel(int limit, int minimum)
    {
        int effective = EffectiveMinimum(limit, minimum);
        return effective == minimum ? Label(minimum) : $"{Label(minimum)}（当前 {Label(effective)}）";
    }

    internal static string MinimumHint(int limit, int minimum)
    {
        int effective = EffectiveMinimum(limit, minimum);
        string status = minimum == 0 ? "关闭后只按时间保留。"
            : $"当前每类最多保底 {effective} 条。";
        return $"在总上限内为 {Categories.Count} 个内置消息分类保留最新记录，空余名额共享。{status}";
    }

    internal static void Apply(MessageTimeline timeline, AppSettings settings) =>
        timeline.ConfigureHistory(settings.HistoryLimit, Categories, settings.HistoryMinimum);
}
