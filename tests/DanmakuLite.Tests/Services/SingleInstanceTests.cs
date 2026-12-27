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
}
