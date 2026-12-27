namespace DanmakuLite.Bilibili.Tests.Api;

// 在请求已发出、返回值尚未交给客户端的时刻切换会话或取消操作。
internal sealed class RequestGate
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);
    private readonly TaskCompletionSource<CancellationToken> _arrived =
        new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _resume = new(TaskCreationOptions.RunContinuationsAsynchronously);

    internal Task PauseAsync(CancellationToken token)
    {
        _arrived.SetResult(token);
        return _resume.Task.WaitAsync(Timeout);
    }

    internal Task<CancellationToken> WaitForRequestAsync() => _arrived.Task.WaitAsync(Timeout);

    internal void Resume() => _resume.SetResult();
}
