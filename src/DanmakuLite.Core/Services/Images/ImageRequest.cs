namespace DanmakuLite.Services.Images;

internal sealed class ImageRequest<T> : IDisposable where T : class
{
    private readonly CancellationTokenSource _stop = new();

    internal ImageRequest(Func<CancellationToken, Task<T?>> load)
    {
        Token = _stop.Token;
        Result = StartAsync(load, Token);
    }

    internal int Waiters { get; set; }
    internal CancellationToken Token { get; }
    internal Task<T?> Result { get; }

    private static async Task<T?> StartAsync(Func<CancellationToken, Task<T?>> load, CancellationToken token)
    {
        // 先登记共享任务。磁盘、解码和调用方代码都在锁外执行。
        await Task.CompletedTask.ConfigureAwait(ConfigureAwaitOptions.ForceYielding);
        token.ThrowIfCancellationRequested();
        return await load(token).ConfigureAwait(false);
    }

    public void Dispose()
    {
        if (Result.IsCompleted)
        {
            _stop.Dispose();
            return;
        }

        _stop.Cancel();
        // 最后一行可能在下载或解码中途被回收，等生产者退出后再释放它使用的令牌源。
        _ = Result.ContinueWith(static (task, state) =>
        {
            _ = task.Exception;
            if (state is CancellationTokenSource stop)
            {
                stop.Dispose();
            }
        }, _stop, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
    }
}
