using System.Collections.ObjectModel;
using System.Collections.Specialized;
using DanmakuLite.Services.Captions;

namespace DanmakuLite.Tests.Services;

public sealed class CaptionHistoryTests
{
    [Fact]
    public void HistoryListUpdatesPartialAndTranslatedRowsWithoutRebuildingTheList()
    {
        CaptionHistory history = new();
        ReadOnlyObservableCollection<CaptionLine> lines = history.Lines;
        List<(NotifyCollectionChangedAction Action, int Index)> changes = new();
        ((INotifyCollectionChanged)lines).CollectionChanged += (_, e) => changes.Add((e.Action, e.NewStartingIndex));
        long first = Assert.IsType<long>(history.Report("早上好", true));
        history.Report("早", false);
        history.Report("早上", false);
        Assert.Equal(new CaptionLine(null, "早上", null), lines[^1]);
        long second = Assert.IsType<long>(history.Report("早上好", true));
        Assert.True(history.SetTranslation(first, "Morning"));
        Assert.Equal(new CaptionLine(first, "早上好", "Morning"), lines[0]);
        Assert.Equal(new CaptionLine(second, "早上好", null), lines[1]);
        history.ClearTranslations();
        Assert.All(lines, line => Assert.Null(line.Translation));
        history.Clear();
        Assert.Same(lines, history.Lines);
        Assert.Empty(lines);
        Assert.Equal([
            (NotifyCollectionChangedAction.Add, 0),
            (NotifyCollectionChangedAction.Add, 1),
            (NotifyCollectionChangedAction.Replace, 1),
            (NotifyCollectionChangedAction.Replace, 1),
            (NotifyCollectionChangedAction.Replace, 0),
            (NotifyCollectionChangedAction.Replace, 0),
            (NotifyCollectionChangedAction.Reset, -1)
        ], changes);
    }

    [Fact]
    public void BlankReportsAndLiveStatusDoNotCreateHistory()
    {
        CaptionHistory history = new();
        history.Report(" ", false);
        history.Report("", true);
        Assert.Empty(history.Current);
        Assert.False(history.Previous());
        Assert.False(history.Next());
        Assert.False(history.Resume());
        history.Report("第一句", true);
        Assert.False(history.Previous());
        Assert.False(history.Reviewing);
        Assert.Equal("第一句", history.Current);
    }

    [Fact]
    public void PartialRevisionsAndFinalResultOccupyOneLine()
    {
        CaptionHistory history = new();
        Assert.Null(history.CurrentNumber);
        history.Report("开场", true);
        history.Report("新", false);
        long next = Assert.IsType<long>(history.CurrentNumber);
        history.Report("新句", false);
        Assert.Equal(next, history.CurrentNumber);
        Assert.Equal("新句", history.Current);
        history.Report("新句子", true);
        Assert.Equal(next, history.CurrentNumber);
        Assert.True(history.SetTranslation(next, "New sentence"));
        Assert.Equal(next, history.CurrentNumber);
        Assert.True(history.Previous());
        Assert.Equal(next - 1, history.CurrentNumber);
        Assert.Equal("开场", history.Current);
        Assert.False(history.Previous());
        Assert.True(history.Next());
        Assert.Equal(next, history.CurrentNumber);
        Assert.Equal("新句子", history.Current);
        Assert.False(history.Reviewing);
        Assert.False(history.Next());
    }

    [Fact]
    public void ReviewStaysOnTheSameLineUntilResumedEvenWhenFinalLinesRepeat()
    {
        CaptionHistory history = new();
        history.Report("开场", true);
        history.Report("谢谢", true);
        Assert.True(history.Previous());
        history.Report("谢谢", true);
        Assert.Equal(2, history.Behind);
        history.Report("下", false);
        history.Report("下一首", false);
        Assert.Equal("开场", history.Current);
        Assert.Equal(3, history.Behind);
        history.Report("下一首歌", true);
        Assert.Equal(3, history.Behind);
        Assert.True(history.Next());
        Assert.Equal("谢谢", history.Current);
        history.Report("晚安", false);
        Assert.True(history.Resume());
        Assert.Equal("晚安", history.Current);
        Assert.Equal(0, history.Behind);
        Assert.False(history.Resume());
    }

    [Fact]
    public void TwoHundredFinalsFitAlongsideAPartialAndEvictionClampsToOldestLine()
    {
        CaptionHistory history = new();
        for (int i = 1; i <= 200; i++)
        {
            history.Report($"第{i}句", true);
        }

        history.Report("临时", false);
        Assert.Equal(201, history.Lines.Count);
        Assert.Null(history.Lines[^1].Id);
        for (int i = 0; i < 200; i++)
        {
            Assert.True(history.Previous());
        }

        Assert.False(history.Previous());
        Assert.Equal("第1句", history.Current);
        history.Report("第201句", true);
        Assert.Equal(200, history.Lines.Count);
        Assert.Equal("第2句", history.Lines[0].Text);
        Assert.Equal("第201句", history.Lines[^1].Text);
        Assert.Equal("第2句", history.Current);
        Assert.Equal(199, history.Behind);
        Assert.True(history.Next());
        history.Report("第202句", true);
        Assert.Equal("第3句", history.Current);
        Assert.False(history.Previous());
        Assert.True(history.Resume());
        Assert.Equal("第202句", history.Current);
    }

    [Fact]
    public void LateTranslationsFollowFinalIdsEvenForRepeatedLinesWhileReviewing()
    {
        CaptionHistory history = new();
        Assert.Null(history.Report(" ", true));
        Assert.Null(history.Report("早", false));
        long first = Assert.IsType<long>(history.Report("早上好", true));
        long second = Assert.IsType<long>(history.Report("早上好", true));
        Assert.True(first > 0 && second > first);
        Assert.True(history.SetTranslation(second, "Good morning"));
        Assert.Equal("Good morning", history.Translation);
        Assert.True(history.Previous());
        Assert.Null(history.Translation);
        Assert.Null(history.Report("正在识别", false));
        Assert.True(history.SetTranslation(first, "Morning"));
        Assert.Equal("早上好", history.Current);
        Assert.Equal("Morning", history.Translation);
        Assert.Equal(2, history.Behind);
        Assert.True(history.Next());
        Assert.Equal("Good morning", history.Translation);
        Assert.True(history.Next());
        Assert.Null(history.Translation);
        Assert.False(history.SetTranslation(second + 1, "Too soon"));
        Assert.False(history.SetTranslation(0, "Ignored"));
    }

    [Fact]
    public void ClearingTranslationsPreservesReviewPositionAndOriginals()
    {
        CaptionHistory history = new();
        long first = Assert.IsType<long>(history.Report("早上好", true));
        long second = Assert.IsType<long>(history.Report("晚安", true));
        Assert.True(history.SetTranslation(first, "Morning"));
        Assert.True(history.SetTranslation(second, "Good night"));
        Assert.True(history.Previous());
        history.ClearTranslations();
        Assert.Null(history.Translation);
        Assert.Equal("早上好", history.Current);
        Assert.Equal(1, history.Behind);
        Assert.False(history.SetTranslation(first, " "));
        Assert.True(history.SetTranslation(first, "おはよう"));
        Assert.Equal("おはよう", history.Translation);
        Assert.True(history.Resume());
        Assert.Equal("晚安", history.Current);
        Assert.Null(history.Translation);
    }

    [Fact]
    public void EvictedAndClearedIdsCannotReceiveLateTranslations()
    {
        CaptionHistory history = new();
        long evicted = Assert.IsType<long>(history.Report("最早", true));
        for (int i = 0; i < 199; i++)
        {
            history.Report("内容", true);
        }

        long previous = Assert.IsType<long>(history.Report("最后", true));
        Assert.False(history.SetTranslation(evicted, "Too late"));
        Assert.True(history.SetTranslation(previous, "Last"));
        history.Clear();
        Assert.Null(history.Translation);
        long next = Assert.IsType<long>(history.Report("新房间", true));
        Assert.True(next > previous);
        Assert.False(history.SetTranslation(previous, "Old room"));
        Assert.Null(history.Translation);
    }

    [Fact]
    public void ClearDropsBothReviewPositionAndPartialText()
    {
        CaptionHistory history = new();
        history.Report("之前", true);
        history.Report("识别中", false);
        Assert.True(history.Previous());
        history.Clear();
        Assert.Empty(history.Current);
        Assert.False(history.Reviewing);
        history.Report("新房间", true);
        Assert.Equal("新房间", history.Current);
        Assert.False(history.Previous());
    }
}
