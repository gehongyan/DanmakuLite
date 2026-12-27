namespace DanmakuLite.Bilibili.Messages;

/// <summary>房间观众或大航海榜单的一条公开记录。</summary>
/// <param name="Rank">从一开始的榜单名次。</param>
/// <param name="Name">已处理匿名展示的昵称。</param>
public sealed record RankEntry(int Rank, string Name)
{
    internal const int MaxRank = 100;

    /// <summary>公开用户编号。匿名或未知时为零。</summary>
    public long UserId { get; init; }

    /// <summary>当前榜单的贡献值或亲密度，未知时为空。</summary>
    public long? Score { get; init; }

    /// <summary>大航海身份，1 总督、2 提督、3 舰长，未知时为零。</summary>
    public int GuardLevel { get; init; }

    /// <summary>陪伴榜的天数，其他榜单或未知时为空。</summary>
    public long? AccompanyDays { get; init; }

    internal static string? DisplayName(string? name) =>
        name?.Trim() is { Length: > 0 and <= 64 } label && !label.Any(char.IsControl) ? label : null;
}
