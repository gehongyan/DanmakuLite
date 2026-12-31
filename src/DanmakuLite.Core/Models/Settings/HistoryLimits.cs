using System.Numerics;
using DanmakuLite.Models.Layout;

namespace DanmakuLite.Models.Settings;

internal static class HistoryLimits
{
    private static readonly LiveEventKind[] Kinds = Enum.GetValues<LiveEventKind>()
        .Where(LiveEventOptions.HasReadMode).ToArray();

    internal const int Default = MessageTimeline.DefaultCapacity;
    internal const string Hint = "「全部」和每个组合分别保留最近的消息。\n调低上限立即生效，置顶和受保护的未读不受影响。";
    internal const string MinimumHint = "单独查看分类时，按所选条数补足该类最近的记录。\n较早的记录不会挤占「全部」和组合列表的位置。";

    internal static IReadOnlyList<int> Choices { get; } =
        Array.AsReadOnly<int>([200, Default, 1000, 2000, 5000, 10000]);

    internal static IReadOnlyList<int> Minimums { get; } = Array.AsReadOnly<int>([0, 20, 50, 100, 200]);

    internal static string Label(int count) => count == 0 ? "关闭" : $"{count:N0} 条";

    internal static void Apply(MessageTimeline timeline, AppSettings settings)
    {
        ChatLayout layout = settings.ChatLayout;
        Dictionary<LiveEventKind, uint> routes = new(Kinds.Length);
        FeedGroup available = FeedGroup.None;
        foreach (LiveEventKind kind in Kinds)
        {
            FeedGroup route = layout.Route(kind);
            routes.Add(kind, (uint)route);
            if (settings.IsEventVisible(kind))
            {
                available |= route;
            }
        }

        HistoryCategories categories = new(routes, (uint)FeedGroup.Interaction, Combined(layout, available));
        timeline.ConfigureHistory(settings.HistoryLimit, categories, settings.HistoryMinimum);
    }

    private static IEnumerable<uint> Combined(ChatLayout layout, FeedGroup available)
    {
        // 自定义标签虽然只有一个标识，但混合多个内置分类时同样按合并后的时间排序。
        foreach (EventGroup group in layout.Groups)
        {
            if ((group.Id & available) != 0 && group.Events.Select(LiveEventOptions.Feed).Distinct().Skip(1).Any())
            {
                yield return (uint)group.Id;
            }
        }

        if (layout.Columns < 2)
        {
            yield break;
        }
        WorkspaceLayout workspace = layout.Workspace ?? WorkspaceLayout.Create(layout, layout.Columns);
        foreach (FeedGroup groups in Leaves(workspace.Root).Concat(workspace.Floating.Select(pane => pane.Groups)))
        {
            uint key = (uint)(groups & available);
            if (BitOperations.PopCount(key) > 1)
            {
                yield return key;
            }
        }
    }

    private static IEnumerable<FeedGroup> Leaves(PaneNode node)
    {
        if (node.Groups != FeedGroup.None)
        {
            return [node.Groups];
        }
        (PaneNode first, PaneNode second) = node.Branches();
        return Leaves(first).Concat(Leaves(second));
    }
}
