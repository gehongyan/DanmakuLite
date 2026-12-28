using System.Threading.Channels;
using DanmakuLite.Services;

namespace DanmakuLite.Tests.Services;

public sealed class SingleInstanceTests
{
    [Fact]
    public async Task EarlyActivationSurvivesStartupAndLaterLaunchesCanWakeAgain()
    {
        string name = $"DanmakuLite.Tests.{Guid.NewGuid():N}";
        using SingleInstance? owner = SingleInstance.TryStart(name);
        Assert.NotNull(owner);
        Assert.Null(SingleInstance.TryStart(name));

        Channel<bool> activated = Channel.CreateUnbounded<bool>();
        using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(5));
        owner.Listen(() => activated.Writer.TryWrite(true));
        Assert.True(await activated.Reader.ReadAsync(timeout.Token));
        Assert.Null(SingleInstance.TryStart(name));
        Assert.True(await activated.Reader.ReadAsync(timeout.Token));
    }

    [Fact]
    public void SimultaneousLaunchesHaveOneOwnerAndClosingAllowsRestart()
    {
        string name = $"DanmakuLite.Tests.{Guid.NewGuid():N}";
        SingleInstance?[] launches = new SingleInstance?[12];
        Parallel.For(0, launches.Length, i => launches[i] = SingleInstance.TryStart(name));
        SingleInstance owner = Assert.Single(launches.OfType<SingleInstance>());
        owner.Listen(() => { });
        owner.Dispose();
        using SingleInstance? restarted = SingleInstance.TryStart(name);
        Assert.NotNull(restarted);
    }

    [Fact]
    public void ClosingAnIdleListenerReleasesOwnershipWithoutRequestingActivation()
    {
        string name = $"DanmakuLite.Tests.{Guid.NewGuid():N}";
        using SingleInstance? owner = SingleInstance.TryStart(name);
        Assert.NotNull(owner);
        int activations = 0;
        owner.Listen(() => Interlocked.Increment(ref activations));
        Assert.Throws<InvalidOperationException>(() => owner.Listen(() => { }));
        owner.Dispose();
        Assert.Equal(0, Volatile.Read(ref activations));
        Assert.Throws<ObjectDisposedException>(() => owner.Listen(() => { }));

        using SingleInstance? restarted = SingleInstance.TryStart(name);
        Assert.NotNull(restarted);
        owner.Dispose();
        Assert.Null(SingleInstance.TryStart(name));
    }

    [Fact]
    public async Task ActivationCanCloseTheInstanceAndImmediatelyRestart()
    {
        string name = $"DanmakuLite.Tests.{Guid.NewGuid():N}";
        using SingleInstance? owner = SingleInstance.TryStart(name);
        Assert.NotNull(owner);
        TaskCompletionSource closed = new(TaskCreationOptions.RunContinuationsAsynchronously);
        owner.Listen(() =>
        {
            owner.Dispose();
            closed.SetResult();
        });
        Assert.Null(SingleInstance.TryStart(name));
        await closed.Task.WaitAsync(TimeSpan.FromSeconds(5));
        using SingleInstance? restarted = SingleInstance.TryStart(name);
        Assert.NotNull(restarted);
    }
}
