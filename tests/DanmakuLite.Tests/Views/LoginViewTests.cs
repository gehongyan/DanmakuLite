using DanmakuLite.Bilibili.Api;
using DanmakuLite.Services.Accounts;
using DanmakuLite.Views;

namespace DanmakuLite.Tests.Views;

[Collection(nameof(WpfCollection))]
public sealed class LoginViewTests(WpfTestHost host)
{
    private static readonly QrLogin Ticket = new("https://example.invalid/qr", "simulated");
    private static readonly Account Viewer = new(71, "模拟观众", null);

    private static QrLoginFlow Flow(Task<QrState> status, Task<Account?> account) => new(
        _ => Task.FromResult(Ticket),
        (_, _) => status,
        _ => account,
        (_, _) => Task.CompletedTask);

    [Fact]
    public Task OnlyTheNewestLoginCanExportItsSessionAfterVerification() => host.RunTaskAsync(async () =>
    {
        LoginView view = new();
        List<Account> accounts = [];
        List<string> sessions = [];
        view.Confirmed += (account, session) =>
        {
            accounts.Add(account);
            sessions.Add(session);
        };

        TaskCompletionSource<Account?> old = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Task<QrState> accepted = Task.FromResult(QrState.Confirmed);
        int exports = 0;
        Task stale = view.StartAsync(Flow(accepted, old.Task), () => $"expired-{++exports}");
        Assert.False(view.RefreshButton.IsEnabled);
        Assert.Null(view.Code.Source);

        TaskCompletionSource<QrState> current = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Task active = view.StartAsync(Flow(current.Task, Task.FromResult<Account?>(Viewer)), () => "current");
        Assert.True(view.RefreshButton.IsEnabled);
        Assert.NotNull(view.Code.Source);
        old.SetResult(new Account(72, "过期账号", null));
        await stale;

        Assert.Equal(0, exports);
        Assert.Empty(sessions);
        Assert.NotNull(view.Code.Source);
        Assert.Equal("等待扫码", view.Hint.Text);
        current.SetResult(QrState.Confirmed);
        await active;
        Assert.Same(Viewer, Assert.Single(accounts));
        Assert.Equal("current", Assert.Single(sessions));
        Assert.Null(view.Code.Source);
    });

    [Fact]
    public Task StopClearsTheCodeAndIgnoresALatePollingError() => host.RunTaskAsync(async () =>
    {
        LoginView view = new();
        TaskCompletionSource<QrState> response = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Task login = view.StartAsync(Flow(response.Task, Task.FromResult<Account?>(Viewer)), () => "unused");
        Assert.NotNull(view.Code.Source);
        view.Stop();
        response.SetException(new InvalidOperationException("private"));
        await login;

        Assert.Null(view.Code.Source);
        Assert.Empty(view.Overlay.Text);
        Assert.Empty(view.Hint.Text);
        Assert.True(view.RefreshButton.IsEnabled);
    });

    [Theory]
    [InlineData(QrState.Expired, "二维码已失效")]
    [InlineData(QrState.Confirmed, "暂时无法登录")]
    public Task MissingIdentityNeverPublishesACredential(QrState state, string message) =>
        host.RunTaskAsync(async () =>
        {
            LoginView view = new();
            int exports = 0;
            int logins = 0;
            view.Confirmed += (_, _) => logins++;
            await view.StartAsync(
                Flow(Task.FromResult(state), Task.FromResult<Account?>(null)),
                () => $"key-{++exports}");

            Assert.Equal(0, logins);
            Assert.Equal(0, exports);
            Assert.Equal(message, view.Overlay.Text);
            Assert.Null(view.Code.Source);
            Assert.True(view.RefreshButton.IsEnabled);
        });

    [Fact]
    public async Task PollingWaitsBetweenRequestsAndNeverRestoresAScannedCode()
    {
        Queue<QrState> replies = new(
        [
            QrState.Waiting,
            QrState.Scanned,
            QrState.Scanned,
            QrState.Waiting,
            QrState.Confirmed
        ]);
        List<string> codes = [];
        List<string> keys = [];
        List<QrState> changes = [];
        List<TimeSpan> delays = [];
        QrLoginFlow flow = new(
            _ => Task.FromResult(Ticket),
            (key, _) =>
            {
                keys.Add(key);
                return Task.FromResult(replies.Dequeue());
            },
            _ => Task.FromResult<Account?>(Viewer),
            (duration, _) =>
            {
                delays.Add(duration);
                return Task.CompletedTask;
            });

        Account? account = await flow.RunAsync(codes.Add, changes.Add, CancellationToken.None);

        Assert.Same(Viewer, account);
        Assert.Equal(Ticket.Url, Assert.Single(codes));
        Assert.Equal([QrState.Scanned, QrState.Confirmed], changes);
        Assert.Equal(5, keys.Count);
        Assert.All(keys, key => Assert.Equal(Ticket.Key, key));
        Assert.Equal(keys.Count, delays.Count);
        Assert.All(delays, duration => Assert.Equal(TimeSpan.FromSeconds(2), duration));
    }
}
