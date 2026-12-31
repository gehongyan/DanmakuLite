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
    public void EachCategoryKeepsItsLatestRowsWithoutDisplacingTheGlobalTail()
    {
        AppSettings settings = new() { HistoryLimit = 200 };
        MessageTimeline timeline = new();
        HistoryLimits.Apply(timeline, settings);
        LiveEventKind[] kinds = [LiveEventKind.Chat, LiveEventKind.Gift, LiveEventKind.SuperChat,
            LiveEventKind.Guard, LiveEventKind.Enter, LiveEventKind.Follow, LiveEventKind.LotteryStart,
            LiveEventKind.Warning];
        foreach (LiveEventKind kind in kinds)
        {
            for (int i = 0; i < 75; i++)
            {
                timeline.Accept(Item(kind, $"{kind}-{i}"));
            }
        }
        Flood(timeline, 2000);

        TimelineEntry[] recent = timeline.Read();
        Assert.Equal(200, recent.Length);
        Assert.All(recent, row => Assert.Equal(MessageKind.Chat, row.Message.Kind));
        Assert.Equal(timeline.LastSequence - 199, recent[0].Sequence);
        Assert.Equal(350, timeline.ReadActivity().ExtraHistory);

        HistoryRanges ranges = new();
        List<TimelineEntry> union = [];
        timeline.CopyVisibleTo(union, false, ranges);
        Assert.Equal(550, union.Count);
        Assert.True(union.Select(row => row.Sequence).SequenceEqual(union.Select(row => row.Sequence).Order()));
        foreach (LiveEventKind kind in kinds.Skip(1))
        {
            uint group = (uint)LiveEventOptions.Feed(kind);
            TimelineEntry[] rows = union.Where(row => row.Message.Category == kind
                && ranges.Includes(row.Sequence, group)).ToArray();
            Assert.Equal(50, rows.Length);
            Assert.Equal($"{kind}-25", rows[0].Message.Id);
            Assert.All(rows, row => Assert.False(ranges.Includes(row.Sequence)));
        }
        settings.HistoryMinimum = 0;
        HistoryLimits.Apply(timeline, settings);
        timeline.CopyVisibleTo(union, false, ranges);
        Assert.Equal(recent, union);
        Assert.Equal(0, timeline.ReadActivity().ExtraHistory);
        Assert.Empty(timeline.Read(MessageKind.Gift));
    }

    [Fact]
    public void ShrinkingKeepsOnlyProtectedExceptionsInAllAndNeverReinsertsOldRowsOnGrowth()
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
        Assert.Equal("sc", Assert.Single(timeline.Read(MessageKind.SuperChat)).Message.Id);
        Assert.Same(gift, timeline.Read()[0]);
        Assert.Equal(61, timeline.Read(MessageKind.Gift).Length);
        Assert.True(timeline.SetPinned(gift, true));
        timeline.SetRead(gift, true);
        Assert.DoesNotContain(gift, timeline.Read());
        Assert.Same(gift, timeline.ReadWithPins()[0]);
        Assert.Equal(1, timeline.ReadWithPins().Count(row => ReferenceEquals(row, gift)));
        settings.HistoryLimit = 500;
        HistoryLimits.Apply(timeline, settings);
        Assert.Equal(200, timeline.ReadActivity().Count);
        Assert.DoesNotContain(timeline.Read(), row => row.Message.Id == "sc");
    }

    [Fact]
    public void MixedTrafficMatchesIndependentRollingWindowsWithSharedMessageIdentities()
    {
        const int limit = 200;
        AppSettings settings = new() { HistoryLimit = limit, HistoryMinimum = 20 };
        const FeedGroup combined = FeedGroup.Gift | FeedGroup.SuperChat;
        MessageTimeline timeline = new();
        HistoryLimits.Apply(timeline, settings);
        timeline.SetActiveHistoryPanels([(uint)combined]);
        LiveEventKind[] choices = [LiveEventKind.Gift, LiveEventKind.SuperChat, LiveEventKind.Warning,
            LiveEventKind.Follow, LiveEventKind.GuardChat];
        List<LiveMessage> messages = [];
        List<TimelineEntry> snapshot = [];
        HistoryRanges ranges = new();
        for (int i = 0; i < 5000; i++)
        {
            LiveEventKind kind = i % 5 != 0 ? LiveEventKind.Chat : choices[(i / 5 + i / 211) % choices.Length];
            LiveMessage item = Item(kind, i.ToString());
            timeline.Accept(item);
            messages.Add(item);
            if (i % 250 != 249)
            {
                continue;
            }

            LiveMessage[] all = messages.TakeLast(limit).ToArray();
            Assert.Equal(all, timeline.Read().Select(row => row.Message));
            HashSet<LiveMessage> expected = [.. all];
            timeline.CopyVisibleTo(snapshot, false, ranges);
            foreach (FeedGroup scope in new[] { FeedGroup.Gift, FeedGroup.SuperChat, FeedGroup.Room,
                FeedGroup.Interaction, FeedGroup.Chat, combined })
            {
                bool Matches(LiveMessage message) => (LiveEventOptions.Feed(message.Event!.Value) & scope) != 0;
                int count = scope == combined ? limit : Math.Max(settings.HistoryMinimum, all.Count(Matches));
                LiveMessage[] window = messages.Where(Matches).TakeLast(count).ToArray();
                expected.UnionWith(window);
                Assert.Equal(window, snapshot.Where(row => Matches(row.Message)
                    && ranges.Includes(row.Sequence, (uint)scope)).Select(row => row.Message));
            }
            Assert.Equal(expected.Count, snapshot.Count);
            Assert.Equal(expected.Count - limit, timeline.ReadActivity().ExtraHistory);
            Assert.All(snapshot, row => Assert.Same(messages[(int)row.Sequence - 1], row.Message));
        }
    }

    [Fact]
    public void RepeatedRegroupingAndResizingRetainsOnlyTheUnionOfConfiguredLists()
    {
        const FeedGroup paid = FeedGroup.Gift | FeedGroup.SuperChat;
        const FeedGroup members = FeedGroup.SuperChat | FeedGroup.Guard;
        FeedGroup[][] layouts = [[paid], [paid, members], [members], []];
        FeedGroup[] singles = [FeedGroup.Chat, FeedGroup.Gift, FeedGroup.SuperChat, FeedGroup.Guard];
        LiveEventKind[] kinds = [LiveEventKind.Gift, LiveEventKind.SuperChat, LiveEventKind.Guard];
        int[] minimums = [50, 0, 200];
        MessageTimeline timeline = new();
        AppSettings settings = new();
        List<LiveMessage> recent = [];
        List<LiveMessage> available = [];
        List<TimelineEntry> snapshot = [];
        HistoryRanges ranges = new();

        for (int round = 0; round < 32; round++)
        {
            FeedGroup[] combined = layouts[round % layouts.Length];
            settings.HistoryLimit = round % 3 == 0 ? 200 : 500;
            settings.HistoryMinimum = minimums[round / 2 % minimums.Length];
            HistoryLimits.Apply(timeline, settings);
            recent = [.. recent.TakeLast(settings.HistoryLimit)];
            // 先调整容量，再重排。前一步已释放的行不能由新组合补回。
            available = Retain(available, round == 0 ? [] : layouts[(round - 1) % layouts.Length]);
            timeline.SetActiveHistoryPanels(Array.ConvertAll(combined, group => (uint)group));
            available = Retain(available, combined);

            for (int i = 0; i < 370; i++)
            {
                LiveEventKind kind = i < 130 ? kinds[(i + round) % kinds.Length] : LiveEventKind.Chat;
                LiveMessage message = Item(kind, $"{round}-{i}");
                timeline.Accept(message);
                recent.Add(message);
                available.Add(message);
            }
            recent = [.. recent.TakeLast(settings.HistoryLimit)];
            available = Retain(available, combined);
            timeline.CopyVisibleTo(snapshot, false, ranges);
            Assert.Equal(recent, timeline.Read().Select(entry => entry.Message));
            Assert.Equal(available, snapshot.Select(entry => entry.Message));
            Assert.Equal(available.Count - recent.Count, timeline.ReadActivity().ExtraHistory);
        }

        List<LiveMessage> Retain(List<LiveMessage> rows, FeedGroup[] panels)
        {
            HashSet<LiveMessage> retained = [.. recent];
            foreach (FeedGroup group in singles.Concat(panels))
            {
                int limit = panels.Contains(group) ? settings.HistoryLimit : settings.HistoryMinimum;
                retained.UnionWith(rows.Where(row => (LiveEventOptions.Feed(row.Event!.Value) & group) != 0)
                    .TakeLast(limit));
            }
            return rows.Where(retained.Contains).ToList();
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
