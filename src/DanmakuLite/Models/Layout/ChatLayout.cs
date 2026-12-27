using System.Collections.Immutable;
using DanmakuLite.Models.Settings;
namespace DanmakuLite.Models.Layout;

internal sealed record ChatLayout
{
    public int Columns { get; init; } = 2;
    public int Chat { get; init; } = 1;
    public int Gift { get; init; } = 2;
    public int SuperChat { get; init; } = 2;
    public int Guard { get; init; } = 2;
    public int Entrance { get; init; } = 3;
    public int Interaction { get; init; } = 3;
    public ImmutableArray<EventGroup> Groups { get; init; } = [];
    public WorkspaceLayout? Workspace { get; init; }

    internal FeedGroup Route(LiveEventKind kind)
    {
        var original = LiveEventOptions.Feed(kind);
        var groups = original;
        foreach (var item in Groups)
        {
            if (!item.Events.Contains(kind)) continue;
            groups |= item.Id;
            if (!item.KeepOriginal) groups &= ~original;
        }
        return groups;
    }

    internal ChatLayout SaveGroup(EventGroup group)
    {
        for (int index = 0; index < Groups.Length; index++)
        {
            if (Groups[index].Id == group.Id) return this with { Groups = Groups.SetItem(index, group) };
        }
        return this with { Groups = Groups.Add(group), Workspace = Workspace?.WithGroup(group.Id) };
    }

    internal ChatLayout DeleteGroup(FeedGroup id) => this with
    {
        Groups = Groups.RemoveAll(group => group.Id == id),
        Workspace = Workspace?.WithoutGroup(id)
    };
}
