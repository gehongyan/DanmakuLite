using DanmakuLite.Bilibili.Messages;
using DanmakuLite.Models;
using DanmakuLite.Models.Layout;
using DanmakuLite.Models.Settings;

namespace DanmakuLite.Tests.Services;

public sealed class HistoryReserveTests
{
    private static LiveMessage Item(LiveEventKind kind, string? id = null)
    {
        MessageKind type = kind switch
        {
            LiveEventKind.Gift => MessageKind.Gift,
            LiveEventKind.SuperChat => MessageKind.SuperChat,
            LiveEventKind.Chat or LiveEventKind.GuardChat => MessageKind.Chat,
            _ => MessageKind.Interaction
        };
        return new(type, "观众", "内容", DateTimeOffset.UnixEpoch, id) { Event = kind };
    }

    private static void Flood(MessageTimeline timeline, int count)
    {
        for (int i = 0; i < count; i++)
        {
            timeline.Accept(Item(LiveEventKind.Chat, Guid.NewGuid().ToString()));
        }
    }

    [Fact]
    public void AllEightGroupsBorrowFreeSlotsAndReclaimThemWithinTheCap()
    {
        AppSettings settings = new() { HistoryLimit = 200 };
        MessageTimeline timeline = new();
        HistoryLimits.Apply(timeline, settings);
        Assert.Equal(25, HistoryLimits.EffectiveMinimum(200, settings.HistoryMinimum));
        Flood(timeline, 400);
        Assert.Equal(200, timeline.Read().Length);
        LiveEventKind[] kinds = Enum.GetValues<LiveEventKind>()
            .Where(kind => LiveEventOptions.Feed(kind) != FeedGroup.None)
            .Where(kind => LiveEventOptions.Feed(kind) != FeedGroup.Room || kind == LiveEventKind.Warning)
            .DistinctBy(LiveEventOptions.Feed).ToArray();
        Assert.Equal(8, kinds.Length);
        foreach (LiveEventKind kind in kinds)
        {
            for (int i = 0; i < 30; i++)
            {
                timeline.Accept(Item(kind));
            }
        }
        Flood(timeline, 2000);

        TimelineEntry[] rows = timeline.Read();
        Assert.Equal(200, rows.Length);
        Assert.True(rows.Select(row => row.Sequence).SequenceEqual(rows.Select(row => row.Sequence).Order()));
        foreach (LiveEventKind kind in kinds)
        {
            Assert.Equal(25, rows.Count(row => row.Message.Category == kind));
        }

        settings.HistoryMinimum = 0;
        HistoryLimits.Apply(timeline, settings);
        Flood(timeline, 200);
        Assert.All(timeline.Read(), row => Assert.Equal(LiveEventKind.Chat, row.Message.Category));
    }

    [Fact]
    public void ShrinkingPreservesEachLatestGroupAndMergesUnreadAcrossGaps()
    {
        MessageTimeline timeline = new();
        AppSettings settings = new();
        HistoryLimits.Apply(timeline, settings);
        timeline.SetRetainedEvents([LiveEventKind.Gift]);
        timeline.Accept(Item(LiveEventKind.SuperChat, "sc"));
        timeline.Accept(Item(LiveEventKind.Gift, "first"));
        TimelineEntry gift = timeline.Read().Last();
        for (int i = 0; i < 60; i++)
        {
            timeline.Accept(Item(LiveEventKind.Gift));
        }
        Flood(timeline, 380);
        settings.HistoryLimit = 200;
        HistoryLimits.Apply(timeline, settings);

        Assert.Equal(200, timeline.ReadActivity().Count);
        Assert.Equal("sc", timeline.Read()[0].Message.Id);
        Assert.Same(gift, timeline.Read()[1]);
        Assert.Equal(61, timeline.Read(MessageKind.Gift).Length);
        Assert.True(timeline.SetPinned(gift, true));
        timeline.SetRead(gift, true);
        Assert.DoesNotContain(gift, timeline.Read());
        Assert.Same(gift, timeline.ReadWithPins()[1]);
        Assert.Equal(1, timeline.ReadWithPins().Count(row => ReferenceEquals(row, gift)));
    }

    [Fact]
    public void MixedTrafficMatchesTheOldestUnprotectedRowPolicy()
    {
        AppSettings settings = new() { HistoryLimit = 200 };
        MessageTimeline timeline = new();
        LiveEventKind[] choices = [LiveEventKind.Chat, LiveEventKind.Gift, LiveEventKind.SuperChat,
            LiveEventKind.Warning, LiveEventKind.Follow, LiveEventKind.GuardChat];
        List<LiveMessage> expected = [];
        for (int i = 0; i < 3000; i++)
        {
            if (i % 250 == 0)
            {
                settings.HistoryLimit = i % 500 == 0 ? 200 : 500;
                settings.HistoryMinimum = HistoryLimits.Minimums[i / 250 % HistoryLimits.Minimums.Count];
                HistoryLimits.Apply(timeline, settings);
                Trim();
            }
            LiveMessage item = Item(choices[(i + i / 17 + i / 211) % choices.Length], i.ToString());
            timeline.Accept(item);
            expected.Add(item);
            Trim();
            if (i % 100 == 99)
            {
                Assert.Equal(expected, timeline.Read().Select(row => row.Message));
            }
        }

        void Trim()
        {
            int floor = HistoryLimits.EffectiveMinimum(settings.HistoryLimit, settings.HistoryMinimum);
            while (expected.Count > settings.HistoryLimit)
            {
                Dictionary<FeedGroup, int> counts = expected.CountBy(msg => LiveEventOptions.Feed(msg.Event!.Value))
                    .ToDictionary();
                expected.RemoveAt(expected.FindIndex(msg => counts[LiveEventOptions.Feed(msg.Event!.Value)] > floor));
            }
        }
    }

    [Fact]
    public void OldIdsStayUniqueAndRenewalsAndRecallsStillFindTheOriginal()
    {
        MessageTimeline timeline = new();
        HistoryLimits.Apply(timeline, new AppSettings { HistoryLimit = 200 });
        timeline.SetVisibleEvents([LiveEventKind.SuperChat, LiveEventKind.Chat, LiveEventKind.Guard,
            LiveEventKind.GuardRenew, LiveEventKind.SuperChatRecall]);
        timeline.Accept(Item(LiveEventKind.SuperChat, "sc-8"));
        timeline.Accept(Item(LiveEventKind.Guard, "order"));
        TimelineEntry guard = timeline.Read()[1];
        timeline.SetRead(guard, true);
        Flood(timeline, 1200);
        timeline.Accept(Item(LiveEventKind.SuperChat, "sc-8"));
        Assert.Single(timeline.Read(MessageKind.SuperChat));
        timeline.Accept(Item(LiveEventKind.GuardRenew, "order"));
        Assert.True(guard.IsInvalidated);
        Assert.True(Assert.Single(timeline.Read(), row => row.Message.Id == "order").IsMarkedRead);
        timeline.Accept(new LiveMessage(MessageKind.SuperChatDelete, "", "", DateTimeOffset.Now, "sc-8"));
        Assert.Contains("内容", timeline.Read().Last().Message.Text);
    }
}
