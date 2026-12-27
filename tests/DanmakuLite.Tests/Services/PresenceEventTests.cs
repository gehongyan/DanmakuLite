using DanmakuLite.Services.Rooms;
using DanmakuLite.Bilibili.Api;
using DanmakuLite.Bilibili.Messages;
using DanmakuLite.Services;
using DanmakuLite.Tests.Views;
using DanmakuLite.Views;

namespace DanmakuLite.Tests.Services;

[Collection(nameof(WpfCollection))]
public sealed class PresenceEventTests(WpfTestHost host)
{
    private static LiveMessage Entrance(long user = 7, LiveEventKind kind = LiveEventKind.Enter) =>
        new(MessageKind.Interaction, "小夏", "进入了直播间", DateTimeOffset.Now, UserId: user) { Event = kind };

    [Theory]
    [InlineData(LiveEventKind.Enter, "普通进场")]
    [InlineData(LiveEventKind.EntryEffect, "特殊进场")]
    [InlineData(LiveEventKind.GuardEntry, "大航海进场")]
    public async Task HeartbeatsAndOtherViewersNeverConfirmPersonalEntrance(LiveEventKind kind, string label)
    {
        using var client = new BilibiliClient();
        var session = new RoomSession(client, new Room(101, 10, "主播", "直播", true, null));
        session.Timeline.SetVisibleEvents([]);
        string request = "", entrance = "";
        var monitor = new PresenceMonitor((_, _, progress, ct) =>
        {
            progress.Report("接口已受理");
            progress.Report("心跳成功");
            return Task.Delay(Timeout.Infinite, ct);
        }, text => request = text, text => entrance = text);
        await host.RunAsync(() =>
        {
            session.Receive(Entrance());
            monitor.Update(true, 7, 101, session);
        });
        session.Receive(Entrance(10, kind));
        session.Receive(Entrance(0));
        session.Receive(Entrance(7, kind) with { IsAnonymous = true });
        session.Receive(Entrance(7, LiveEventKind.Share));
        session.Receive(new LiveMessage(MessageKind.Chat, "小夏", "晚上好", DateTimeOffset.Now, UserId: 7)
            { Event = LiveEventKind.GuardChat });
        await host.RunAsync(() =>
        {
            Assert.Equal("心跳成功", request);
            Assert.Empty(entrance);
        });
        session.Receive(Entrance(7, kind));
        await host.RunAsync(() =>
        {
            Assert.Contains(label, entrance);
            Assert.Empty(session.Timeline.Read());
            monitor.Stop();
        });
    }

    [Fact]
    public async Task ObservesDuringInitializationAndRejectsDelayedEventsFromPreviousAttempt()
    {
        using var client = new BilibiliClient();
        var session = new RoomSession(client, new Room(101, 10, "主播", "直播", true, null));
        string status = "";
        int attempts = 0;
        var monitor = new PresenceMonitor((_, _, _, ct) =>
        {
            if (++attempts == 1) session.Receive(Entrance(7, LiveEventKind.EntryEffect));
            return Task.Delay(Timeout.Infinite, ct);
        }, _ => { }, text => status = text);
        await host.RunAsync(() => monitor.Update(true, 7, 101, session));
        await host.RunAsync(() =>
        {
            Assert.Contains("特殊进场", status);
            session.Receive(Entrance());
            monitor.Update(false, 7, 101, session);
            Assert.Empty(status);
            monitor.Update(true, 7, 101, session);
            monitor.Update(true, 7, 101, session);
        });
        await host.RunAsync(() =>
        {
            Assert.Empty(status);
            Assert.Equal(2, attempts);
            monitor.Stop();
        });
    }

    [Fact]
    public Task VerifiedEntranceCanBeInspectedWithoutExtraStatusRows() => host.RunAsync(() =>
    {
        var view = new SettingsView();
        view.ShowPresence("观看心跳成功");
        view.ShowEntrance("本机收到本人的普通进场推送");
        Assert.Equal("观看心跳成功", view.PresenceStatus.Text);
        Assert.Equal("本机收到本人的普通进场推送", view.PresenceStatus.ToolTip);
        view.ShowEntrance("");
        Assert.Null(view.PresenceStatus.ToolTip);
    });
}
