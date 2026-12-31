namespace DanmakuLite.Services.Diagnostics;

internal readonly record struct DurationSummary(long Count, double MeanMs, double P99Ms, double MaximumMs);
