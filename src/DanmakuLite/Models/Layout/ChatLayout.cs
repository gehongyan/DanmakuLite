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

    // 切换预设、重新读取设置都会构造新集合。内容相同就复用面板和滚动位置。
    public bool Equals(ChatLayout? other) =>
        ReferenceEquals(this, other) ||
        other is not null &&
        Columns == other.Columns &&
        Chat == other.Chat &&
        Gift == other.Gift &&
        SuperChat == other.SuperChat &&
        Guard == other.Guard &&
        Entrance == other.Entrance &&
        Interaction == other.Interaction &&
        Workspace == other.Workspace &&
        Groups.AsSpan().SequenceEqual(other.Groups.AsSpan());

    public override int GetHashCode()
    {
        HashCode hash = new();
        hash.Add(Columns);
        hash.Add(Chat);
        hash.Add(Gift);
        hash.Add(SuperChat);
        hash.Add(Guard);
        hash.Add(Entrance);
        hash.Add(Interaction);
        hash.Add(Workspace);
        foreach (EventGroup group in Groups.AsSpan())
        {
            hash.Add(group);
        }

        return hash.ToHashCode();
    }

    internal FeedGroup Route(LiveEventKind kind)
    {
        FeedGroup original = LiveEventOptions.Feed(kind);
        FeedGroup groups = original;
        foreach (EventGroup item in Groups)
        {
            if (!item.Events.Contains(kind))
            {
                continue;
            }

            groups |= item.Id;
            if (!item.KeepOriginal)
            {
                groups &= ~original;
            }
        }
        return groups;
    }

    internal ChatLayout SaveGroup(EventGroup group)
    {
        for (int index = 0; index < Groups.Length; index++)
        {
            if (Groups[index].Id == group.Id)
            {
                return this with { Groups = Groups.SetItem(index, group) };
            }
        }
        return this with { Groups = Groups.Add(group), Workspace = Workspace?.WithGroup(group.Id) };
    }

    internal ChatLayout DeleteGroup(FeedGroup id) => this with
    {
        Groups = Groups.RemoveAll(group => group.Id == id),
        Workspace = Workspace?.WithoutGroup(id)
    };
}
