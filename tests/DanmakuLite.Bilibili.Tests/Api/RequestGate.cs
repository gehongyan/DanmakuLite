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
        // 模拟传输层已经收到响应。即使请求刚被取消，也让客户端处理这份迟到的结果。
        return _resume.Task.WaitAsync(Timeout, CancellationToken.None);
    }

    internal Task<CancellationToken> WaitForRequestAsync() => _arrived.Task.WaitAsync(Timeout);

    internal void Resume() => _resume.SetResult();
}
