namespace DanmakuLite.Services.Rooms;

// 只有手动点击才会启动一批。批次在达到上限或等待期结束时提交一次，绝不重试或补点。
internal sealed class RoomLikes(ComposerSession session)
{
    private CancellationTokenSource? _batch;
    private TaskCompletionSource? _full;
    private LikePolicy? _policy;
    private long? _last;
    private long? _failed;
    private int _clicks;
    private bool _live;

    internal event Action? Changed;
    internal int Pending => _clicks;
    internal bool Enabled => _live && !session.Token.IsCancellationRequested
        && (_batch == null || _full is { Task.IsCompleted: false });
    internal string Hint => !_live ? "开播后可点赞"
        : Pending > 0 ? $"已点击 {Pending} 次，等待提交"
        : _batch != null ? "正在获取点赞权限"
        : "为主播点赞";

    internal void SetLive(bool live)
    {
        if (_live == live)
        {
            return;
        }

        _live = live;
        if (!live)
        {
            CancellationTokenSource? old = _batch;
            ResetBatch();
            _last = null;
            _failed = null;
            old?.Cancel();
        }
        Changed?.Invoke();
    }

    internal Task TapAsync()
    {
        if (!Enabled || _failed is { } failed && session.Clock.GetElapsedTime(failed) < TimeSpan.FromSeconds(5)
            || _last is { } last && _policy != null
            && session.Clock.GetElapsedTime(last) < _policy.Cooldown)
        {
            return Task.CompletedTask;
        }

        if (_batch == null)
        {
            return SubmitAsync();
        }

        CountClick();
        return Task.CompletedTask;
    }

    private void CountClick()
    {
        _last = session.Clock.GetTimestamp();
        _clicks++;
        if (_policy != null && _clicks >= _policy.BatchSize)
        {
            _full?.TrySetResult();
        }
        Changed?.Invoke();
    }

    private async Task SubmitAsync()
    {
        using CancellationTokenSource batch = CancellationTokenSource.CreateLinkedTokenSource(session.Token);
        _batch = batch;
        CancellationToken token = batch.Token;
        Changed?.Invoke();
        try
        {
            LikePolicy policy = await session.Api.GetLikePolicyAsync(session.Target, token);
            token.ThrowIfCancellationRequested();
            if (policy.Blocked)
            {
                session.Notify("当前直播间暂不支持点赞");
                return;
            }

            _failed = null;
            _policy = policy;
            TaskCompletionSource full = new(TaskCreationOptions.RunContinuationsAsynchronously);
            _full = full;
            CountClick();
            try
            {
                await full.Task.WaitAsync(policy.ReportAfter, session.Clock, token);
            }
            catch (TimeoutException)
            {
                // 普通点击通常由等待期结束触发提交。
            }
            token.ThrowIfCancellationRequested();
            _full = null;
            Changed?.Invoke();
            await session.Api.LikeAsync(session.Target, _clicks, token);
            token.ThrowIfCancellationRequested();
        }
        catch (Exception error)
        {
            if (!token.IsCancellationRequested)
            {
                _failed = session.Clock.GetTimestamp();
                session.ReportError(error);
            }
        }
        finally
        {
            if (_batch == batch)
            {
                ResetBatch();
                if (!token.IsCancellationRequested)
                {
                    Changed?.Invoke();
                }
            }
        }
    }

    private void ResetBatch()
    {
        _batch = null;
        _full = null;
        _clicks = 0;
    }
}
