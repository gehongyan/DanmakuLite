using System.Net.Http;
using System.Windows.Threading;
using DanmakuLite.Bilibili.Api;
using DanmakuLite.Services.Rooms;
using DanmakuLite.Tests.Views;

namespace DanmakuLite.Tests.Services;

[Collection(nameof(WpfCollection))]
public sealed class DanmakuLimitMonitorTests(WpfTestHost host)
{
    [Fact]
    public void SignedInEntryPrefetchesOnceAndOnlyAnEditRefreshesTheExpiredLimit()
    {
        ManualClock time = new();
        int queries = 0;
        List<int?> results = [];
        DanmakuLimitMonitor monitor = new((_, _, _) => Task.FromResult(new ComposerProfile(40 * ++queries)),
            results.Add, time);

        monitor.Request();
        monitor.Attach(101, 0);
        monitor.UpdateConnection(waitingForPresence: false);
        monitor.Request();
        Assert.Equal(0, queries);

        monitor.Attach(101, 71);
        monitor.UpdateConnection(waitingForPresence: false);
        Assert.Equal(40, monitor.Limit);
        Assert.Equal(1, queries);
        monitor.Request();
        time.Advance(299_999);
        monitor.Request();
        Assert.Equal(1, queries);
        time.Advance(1);
        monitor.UpdateConnection(waitingForPresence: false);
        Assert.Equal(1, queries);
        monitor.Request();
        Assert.Equal(80, monitor.Limit);
        monitor.Attach(102, 71);
        Assert.Null(monitor.Limit);
        monitor.UpdateConnection(waitingForPresence: false);
        Assert.Equal(3, queries);
        Assert.Equal([40, 80, null, 120], results);
    }

    [Fact]
    public void UnavailableLimitFallsBackToThePlatformAndBacksOffUntilANewEdit()
    {
        ManualClock time = new();
        int queries = 0;
        List<int?> results = [];
        DanmakuLimitMonitor monitor = new((_, _, _) => ++queries switch
        {
            1 => Task.FromResult(new ComposerProfile(40)),
            2 => Task.FromException<ComposerProfile>(new HttpRequestException()),
            _ => Task.FromResult(new ComposerProfile(80))
        }, results.Add, time);
        monitor.Attach(101, 71);
        monitor.Request();
        time.Advance(300_000);
        monitor.Request();
        Assert.Null(monitor.Limit);
        time.Advance(59_999);
        monitor.Request();
        Assert.Equal(2, queries);
        time.Advance(1);
        monitor.UpdateConnection(waitingForPresence: false);
        Assert.Equal(2, queries);
        monitor.Request();
        Assert.Equal([40, null, 80], results);
    }

    [Fact]
    public Task AChangedRoomOrLoginRejectsLateResultsEvenIfTheServerIgnoresCancellation() =>
        host.RunTaskAsync(async () =>
        {
            TaskCompletionSource<ComposerProfile> pending = new(TaskCreationOptions.RunContinuationsAsynchronously);
            List<(long Room, long User, CancellationToken Token)> calls = [];
            List<int?> results = [];
            DanmakuLimitMonitor monitor = new((room, user, token) =>
            {
                calls.Add((room, user, token));
                return calls.Count == 1 ? pending.Task : Task.FromResult(new ComposerProfile(60));
            }, results.Add);

            monitor.Attach(101, 71);
            monitor.UpdateConnection(waitingForPresence: false);
            monitor.Request();
            Assert.Single(calls);
            monitor.Attach(102, 72);
            Assert.True(calls[0].Token.IsCancellationRequested);
            monitor.UpdateConnection(waitingForPresence: false);
            Assert.Equal((102L, 72L), (calls[1].Room, calls[1].User));
            pending.SetResult(new ComposerProfile(20));
            await Dispatcher.Yield(DispatcherPriority.Background);
            Assert.Equal(60, monitor.Limit);
            Assert.Equal([60], results);
        });

    [Fact]
    public Task PresenceSatisfiesAnEarlyEditAndCannotUpdateAnotherRoom() => host.RunTaskAsync(async () =>
    {
        int queries = 0;
        List<int?> results = [];
        DanmakuLimitMonitor monitor = new((_, _, _) => Task.FromResult(new ComposerProfile(++queries)), results.Add);
        monitor.Attach(101, 71);
        monitor.UpdateConnection(waitingForPresence: true);
        monitor.Request();
        using CancellationTokenSource connection = new();
        IProgress<ComposerProfile> info = monitor.ObservePresence(connection.Token);
        monitor.UpdateConnection(waitingForPresence: false);
        monitor.Request();
        info.Report(new ComposerProfile(80));
        await Dispatcher.Yield(DispatcherPriority.Background);
        Assert.Equal(80, monitor.Limit);
        Assert.Equal(0, queries);
        info.Report(new ComposerProfile(20));
        monitor.Attach(102, 71);
        await Dispatcher.Yield(DispatcherPriority.Background);
        Assert.Null(monitor.Limit);
        Assert.Equal([80, null], results);
    });

    [Fact]
    public Task StartingPresenceCancelsThePrefetchAndIgnoresItsLateResponse() => host.RunTaskAsync(async () =>
    {
        TaskCompletionSource<ComposerProfile> pending = new(TaskCreationOptions.RunContinuationsAsynchronously);
        CancellationToken lookup = default;
        List<int?> results = [];
        DanmakuLimitMonitor monitor = new((_, _, token) =>
        {
            lookup = token;
            return pending.Task;
        }, results.Add);

        monitor.Attach(101, 71);
        monitor.UpdateConnection(waitingForPresence: false);
        using CancellationTokenSource connection = new();
        IProgress<ComposerProfile> entry = monitor.ObservePresence(connection.Token);
        Assert.True(lookup.IsCancellationRequested);
        entry.Report(new ComposerProfile(80));
        pending.SetResult(new ComposerProfile(20));
        await Dispatcher.Yield(DispatcherPriority.Background);
        Assert.Equal([80], results);
        Assert.Equal(80, monitor.Limit);
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AnUnsuccessfulConnectionFallsBackOnceEvenWithNoDraft(bool editWhileConnecting)
    {
        int queries = 0;
        DanmakuLimitMonitor monitor = new((_, _, _) => Task.FromResult(new ComposerProfile(++queries)), _ => { });
        monitor.Attach(101, 71);
        monitor.UpdateConnection(waitingForPresence: true);
        if (editWhileConnecting)
        {
            monitor.Request();
        }
        Assert.Equal(0, queries);
        monitor.UpdateConnection(waitingForPresence: false);
        monitor.UpdateConnection(waitingForPresence: false);
        Assert.Equal(1, queries);
    }
}
