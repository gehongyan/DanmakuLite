namespace DanmakuLite.Bilibili.Messages;

/// <summary>高能榜上的一项公开展示信息。</summary>
/// <param name="Rank">从一开始的榜单名次。</param>
/// <param name="Name">已处理匿名展示的昵称。</param>
public sealed record RankEntry(int Rank, string Name)
{
    internal const int MaxRank = 100;
}
