namespace DanmakuLite.Bilibili.Messages;

public sealed record RankEntry(int Rank, string Name)
{
    internal const int MaxRank = 100;
}
