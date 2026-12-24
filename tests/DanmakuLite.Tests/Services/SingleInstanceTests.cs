using DanmakuLite.Services;

namespace DanmakuLite.Tests.Services;

public sealed class SingleInstanceTests
{
    [Fact]
    public async Task EarlyActivationSurvivesStartupAndLaterLaunchesCanWakeAgain()
    {
        string name = $"DanmakuLite.Tests.{Guid.NewGuid():N}";
        using var owner = SingleInstance.TryStart(name);
        Assert.NotNull(owner);
        Assert.Null(SingleInstance.TryStart(name));

        using var activated = new SemaphoreSlim(0);
        owner.Listen(() => activated.Release());
        Assert.True(await activated.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.Null(SingleInstance.TryStart(name));
        Assert.True(await activated.WaitAsync(TimeSpan.FromSeconds(5)));
    }

    [Fact]
    public void SimultaneousLaunchesHaveOneOwnerAndClosingAllowsRestart()
    {
        string name = $"DanmakuLite.Tests.{Guid.NewGuid():N}";
        var launches = new SingleInstance?[12];
        Parallel.For(0, launches.Length, i => launches[i] = SingleInstance.TryStart(name));
        var owner = Assert.Single(launches.OfType<SingleInstance>());
        owner.Listen(() => { });
        owner.Dispose();
        using var restarted = SingleInstance.TryStart(name);
        Assert.NotNull(restarted);
    }
}
