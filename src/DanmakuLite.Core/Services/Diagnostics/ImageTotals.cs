namespace DanmakuLite.Services.Diagnostics;

internal readonly record struct ImageTotals(long MemoryBytes, long DiskBytes, long DiskHits, long DiskReads);
