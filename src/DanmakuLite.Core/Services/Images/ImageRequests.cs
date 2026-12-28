namespace DanmakuLite.Services.Images;

// 相同资源共享任务。某个控件离屏只取消自己的等待，最后一个使用者离开才取消实际工作。
internal sealed class ImageRequests<TKey, TImage> where TKey : notnull where TImage : class
{
    private readonly Dictionary<TKey, ImageRequest<TImage>> _pending = [];

    internal async Task<TImage?> RunAsync(
        TKey key,
        Func<CancellationToken, Task<TImage?>> load,
        CancellationToken token)
    {
        if (token.IsCancellationRequested)
        {
            return null;
        }

        ImageRequest<TImage> request;
        lock (_pending)
        {
            if (!_pending.TryGetValue(key, out ImageRequest<TImage>? current))
            {
                current = new ImageRequest<TImage>(load);
                _pending.Add(key, current);
            }

            request = current;
            request.Waiters++;
        }

        try
        {
            TImage? result = await request.Result.WaitAsync(token).ConfigureAwait(false);
            return token.IsCancellationRequested || request.Token.IsCancellationRequested ? null : result;
        }
        catch (OperationCanceledException)
        {
            return null;
        }
        finally
        {
            bool retire;
            lock (_pending)
            {
                retire = --request.Waiters == 0 && _pending.GetValueOrDefault(key) == request;
                if (retire)
                {
                    _pending.Remove(key);
                }
            }

            if (retire)
            {
                request.Dispose();
            }
        }
    }

    internal void Clear()
    {
        ImageRequest<TImage>[] requests;
        lock (_pending)
        {
            requests = [.. _pending.Values];
            _pending.Clear();
        }

        foreach (ImageRequest<TImage> request in requests)
        {
            request.Dispose();
        }
    }
}
