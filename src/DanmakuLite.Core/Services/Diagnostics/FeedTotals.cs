namespace DanmakuLite.Services.Diagnostics;

internal readonly record struct FeedTotals(
    long Received,
    long Displayed,
    long Evicted,
    long Pending,
    int History,
    int Limit,
    int ExtraHistory = 0);
