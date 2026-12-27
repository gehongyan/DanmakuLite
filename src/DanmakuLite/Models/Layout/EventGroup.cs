using System.Collections;

namespace DanmakuLite.Models.Layout;

internal sealed record EventGroup(FeedGroup Id, string Name, LiveEventKind[] Events, bool KeepOriginal = true)
{
    internal const int MaxNameLength = 12;

    public bool Equals(EventGroup? other) =>
        ReferenceEquals(this, other)
        || other is not null
        && Id == other.Id
        && Name == other.Name
        && KeepOriginal == other.KeepOriginal
        && StructuralComparisons.StructuralEqualityComparer.Equals(Events, other.Events);

    public override int GetHashCode() =>
        HashCode.Combine(Id, Name, KeepOriginal, StructuralComparisons.StructuralEqualityComparer.GetHashCode(Events));

    internal static bool IsValidName(string name) =>
        name.Length is > 0 and <= MaxNameLength && !name.Any(char.IsControl);

    internal static readonly (FeedGroup Group, string Name)[] BuiltIn =
    [
        (FeedGroup.Chat, "弹幕"), (FeedGroup.Gift, "礼物"), (FeedGroup.SuperChat, "SC"),
        (FeedGroup.Guard, "大航海"), (FeedGroup.Entrance, "进场"), (FeedGroup.Interaction, "互动"),
        (FeedGroup.Activity, "活动"), (FeedGroup.Room, "房间动态"),
        (FeedGroup.Captions, "字幕"), (FeedGroup.Rank, "高能榜"), (FeedGroup.GuardMembers, "大航海成员")
    ];

    internal static bool IsTool(FeedGroup id) =>
        id is FeedGroup.Captions or FeedGroup.Rank or FeedGroup.GuardMembers;

    internal static FeedGroup NextId(IEnumerable<EventGroup> groups)
    {
        FeedGroup free = groups.Aggregate(FeedGroup.Custom, (mask, item) => mask & ~item.Id);
        return free & (FeedGroup)(-(int)free);
    }
}
