using DanmakuLite.Bilibili.Messages;
using DanmakuLite.Models;
using DanmakuLite.Models.Settings;
using DanmakuLite.ViewModels;
using DanmakuLite.Views;

namespace DanmakuLite.Tests.Views;

[Collection(nameof(WpfCollection))]
public sealed class MessageRefreshTests(WpfTestHost host)
{
    [Fact]
    public Task UnreadRowsCanChangeInTheMiddleWithoutChangingCountOrLastRow() => host.RunAsync(() =>
    {
        AppSettings settings = new() { OnlyUnread = true };
        settings.SetReadMode(LiveEventKind.Chat, ReadMode.Manual);
        MessageTimeline timeline = new();
        for (int i = 1; i <= 4; i++)
        {
            timeline.Accept(new LiveMessage(MessageKind.Chat, "观众", $"第 {i} 条", DateTimeOffset.UnixEpoch));
        }

        TimelineEntry[] entries = timeline.Read();
        timeline.SetRead(entries[1], true);
        ChatView view = new();
        view.Configure(settings, compact: false);
        view.Attach(101, timeline);
        ChatLine[] before = view.Feed.Items.Cast<ChatLine>().ToArray();
        Assert.Equal([1L, 3L, 4L], before.Select(line => line.Sequence));

        timeline.SetRead(entries[1], false);
        timeline.SetRead(entries[2], true);
        view.Refresh();

        ChatLine[] after = view.Feed.Items.Cast<ChatLine>().ToArray();
        Assert.Equal([1L, 2L, 4L], after.Select(line => line.Sequence));
        Assert.Same(before[0], after[0]);
        Assert.Same(before[^1], after[^1]);
        Assert.Equal(3, view.Tabs.All.Unread);
    });
}
