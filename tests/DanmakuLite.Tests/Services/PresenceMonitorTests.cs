using DanmakuLite.Services.Rooms;
using DanmakuLite.Bilibili.Api;
using DanmakuLite.Models;
using DanmakuLite.Services;
using DanmakuLite.Tests.Views;

namespace DanmakuLite.Tests.Services;

[Collection(nameof(WpfCollection))]
public sealed class PresenceMonitorTests(WpfTestHost host)
{
    [Fact]
    public Task RequiresEnabledPresenceAndAnAccountInAConnectedLiveRoom() => host.RunAsync(() =>
    {
        var tokens = new List<CancellationToken>();
        var monitor = new PresenceMonitor((_, _, _, ct) =>
        {
            tokens.Add(ct);
            return Task.Delay(Timeout.Infinite, ct);
        }, _ => { });

        monitor.Update(false, 7, 10);
        monitor.Update(true, 0, 10);
        monitor.Update(true, 7, 0);
        Assert.Empty(tokens);
        monitor.Update(true, 7, 10);
        monitor.Update(true, 7, 10);
        Assert.False(Assert.Single(tokens).IsCancellationRequested);
        monitor.Update(true, 7, 11);
        Assert.True(tokens[0].IsCancellationRequested);
        monitor.Update(true, 8, 11);
        Assert.True(tokens[1].IsCancellationRequested);
        monitor.Update(true, 8, 0);
        Assert.True(tokens[2].IsCancellationRequested);
        monitor.Update(true, 8, 11);
        monitor.Update(false, 8, 11);
        Assert.True(tokens[3].IsCancellationRequested);
        monitor.Update(true, 8, 11);
        monitor.Update(true, 0, 11);
        Assert.True(tokens[4].IsCancellationRequested);
        monitor.Update(true, 8, 11);
        monitor.Stop();
        Assert.True(tokens[5].IsCancellationRequested);
        Assert.Equal(6, tokens.Count);
    });

    [Fact]
    public async Task QueuedStatusFromPreviousRoomCannotAffectNewRoom()
    {
        var statuses = new List<string>();
        PresenceMonitor? monitor = null;
        await host.RunAsync(() =>
        {
            monitor = new PresenceMonitor((room, _, progress, ct) =>
            {
                progress.Report($"心跳 {room}");
                return Task.Delay(Timeout.Infinite, ct);
            }, statuses.Add);
            monitor.Update(true, 7, 10);
            monitor.Update(true, 7, 20);
        });
        await host.RunAsync(() =>
        {
            monitor!.Stop();
            Assert.DoesNotContain("心跳 10", statuses);
            Assert.Equal("心跳 20", statuses.Last());
        });
    }

    [Fact]
    public Task RejectionIsVisibleWithoutRepeatedEntriesOnUnrelatedSettingsChanges() => host.RunAsync(() =>
    {
        int count = 0;
        string hint = "";
        var monitor = new PresenceMonitor((_, _, _, _) =>
        {
            count++;
            throw new BilibiliException(-412, "平台拒绝");
        }, text => hint = text);

        monitor.Update(true, 7, 10);
        monitor.Update(true, 7, 10);
        Assert.Equal(1, count);
        Assert.Contains("平台拒绝", hint);
        monitor.Update(false, 7, 10);
        monitor.Update(true, 7, 10);
        Assert.Equal(2, count);
    });

    [Theory]
    [InlineData(0, 7, false, true)]
    [InlineData(7, 7, false, true)]
    [InlineData(7, 8, true, false)]
    [InlineData(7, 0, true, false)]
    public void OnlyLogoutOrAccountChangeRestoresBothPresenceDefaults(long owner, long nextUser,
        bool expectedViewer, bool expectedStreamer)
    {
        var options = new AppSettings { Owner = owner, MaintainPresence = false };
        options.SwitchPreset("主播");
        options.MaintainPresence = true;
        options.SwitchAccount(nextUser);
        Assert.Equal(expectedStreamer, options.MaintainPresence);
        options.SwitchPreset("观众");
        Assert.Equal(expectedViewer, options.MaintainPresence);
    }
}
