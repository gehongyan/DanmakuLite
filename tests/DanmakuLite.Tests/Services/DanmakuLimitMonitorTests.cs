using System.Net.Http;
using System.Windows.Threading;
using DanmakuLite.Services.Rooms;
using DanmakuLite.Tests.Views;

namespace DanmakuLite.Tests.Services;

[Collection(nameof(WpfCollection))]
public sealed class DanmakuLimitMonitorTests(WpfTestHost host)
{
    [Fact]
    public void QueriesOnlyOnDemandAndNeverPollsWhenTheRoomIsOffline()
    {
        ManualClock time = new();
        int queries = 0;
        List<int?> results = [];
        DanmakuLimitMonitor monitor = new((_, _, _) => Task.FromResult<int?>(40 * ++queries), results.Add, time);

        monitor.Request();
        monitor.Attach(101, 0);
        monitor.Request();
        monitor.Attach(101, 71);
        monitor.UpdateConnection(waitingForPresence: false, hasDraft: false);
        Assert.Equal(0, queries);
        monitor.Request();
        time.Advance(299_999);
        monitor.Request();
        Assert.Equal(1, queries);
        time.Advance(1);
        monitor.UpdateConnection(waitingForPresence: false, hasDraft: true);
        Assert.Equal(1, queries);
        monitor.Request();
        Assert.Equal(80, monitor.Limit);
        monitor.Attach(102, 71);
        Assert.Null(monitor.Limit);
        monitor.UpdateConnection(waitingForPresence: false, hasDraft: true);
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
            1 => Task.FromResult<int?>(40),
            2 => Task.FromException<int?>(new HttpRequestException()),
            _ => Task.FromResult<int?>(80)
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
        monitor.UpdateConnection(waitingForPresence: false, hasDraft: true);
        Assert.Equal(2, queries);
        monitor.Request();
        Assert.Equal([40, null, 80], results);
    }

    [Fact]
    public Task AChangedRoomOrLoginRejectsLateResultsEvenIfTheServerIgnoresCancellation() =>
        host.RunTaskAsync(async () =>
        {
            TaskCompletionSource<int?> pending = new(TaskCreationOptions.RunContinuationsAsynchronously);
            List<(long Room, long User, CancellationToken Token)> calls = [];
            List<int?> results = [];
            DanmakuLimitMonitor monitor = new((room, user, token) =>
            {
                calls.Add((room, user, token));
                return calls.Count == 1 ? pending.Task : Task.FromResult<int?>(60);
            }, results.Add);

            monitor.Attach(101, 71);
            monitor.Request();
            monitor.Request();
            Assert.Single(calls);
            monitor.Attach(102, 72);
            Assert.True(calls[0].Token.IsCancellationRequested);
            monitor.Request();
            Assert.Equal((102L, 72L), (calls[1].Room, calls[1].User));
            pending.SetResult(20);
            await Dispatcher.Yield(DispatcherPriority.Background);
            Assert.Equal(60, monitor.Limit);
            Assert.Equal([60], results);
        });

    [Fact]
    public Task PresenceSatisfiesAnEarlyEditAndCannotUpdateAnotherRoom() => host.RunTaskAsync(async () =>
    {
        int queries = 0;
        List<int?> results = [];
        DanmakuLimitMonitor monitor = new((_, _, _) => Task.FromResult<int?>(++queries), results.Add);
        monitor.Attach(101, 71);
        monitor.UpdateConnection(waitingForPresence: true, hasDraft: false);
        monitor.Request();
        using CancellationTokenSource connection = new();
        IProgress<int?> info = monitor.ObservePresence(connection.Token);
        monitor.UpdateConnection(waitingForPresence: false, hasDraft: true);
        monitor.Request();
        info.Report(80);
        await Dispatcher.Yield(DispatcherPriority.Background);
        Assert.Equal(80, monitor.Limit);
        Assert.Equal(0, queries);
        info.Report(20);
        monitor.Attach(102, 71);
        await Dispatcher.Yield(DispatcherPriority.Background);
        Assert.Null(monitor.Limit);
        Assert.Equal([80, null], results);
    });

    [Fact]
    public void AnUnsuccessfulConnectionAllowsTheDeferredLookup()
    {
        int queries = 0;
        DanmakuLimitMonitor monitor = new((_, _, _) => Task.FromResult<int?>(++queries), _ => { });
        monitor.Attach(101, 71);
        monitor.UpdateConnection(waitingForPresence: true, hasDraft: false);
        monitor.Request();
        Assert.Equal(0, queries);
        monitor.UpdateConnection(waitingForPresence: false, hasDraft: false);
        Assert.Equal(1, queries);
    }
}
