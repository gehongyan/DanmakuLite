namespace DanmakuLite.Tests.Services.Diagnostics;

// MeterListener 接收整个进程发布的指标。隔离并行运行的其他窗口，避免同名计数相互覆盖。
[CollectionDefinition(nameof(MeterListenerCollection), DisableParallelization = true)]
public sealed class MeterListenerCollection { }
