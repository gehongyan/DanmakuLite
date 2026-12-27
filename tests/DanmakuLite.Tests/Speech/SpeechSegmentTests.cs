using DanmakuLite.Speech.Recognition;

namespace DanmakuLite.Tests.Speech;

public sealed class SpeechSegmentTests
{
    private static readonly float[] Silence = new float[1_600];
    private static readonly float[] Voice = Enumerable.Repeat(0.1f, 1_600).ToArray();

    [Fact]
    public void RepeatedPartialResultsAreSkippedAndTheLastTextSurvivesAnEmptyFinalResult()
    {
        List<(string, bool)> results = [];
        List<int> lengths = [];
        SpeechSegment segment = new(samples =>
        {
            lengths.Add(samples.Length);
            return lengths.Count < 3 ? "字幕" : "";
        }, (text, final) => results.Add((text, final)));

        for (int i = 0; i < 24; i++)
        {
            segment.Append(Voice);
        }

        for (int i = 0; i < 6; i++)
        {
            segment.Append(Silence);
        }

        segment.Finish();

        Assert.Equal([1_600 * 12, 1_600 * 24, 1_600 * 26], lengths);
        Assert.Equal([("字幕", false), ("字幕", true)], results);
    }

    [Fact]
    public void SilenceAndOneShortImpulseDoNotStartRecognition()
    {
        SpeechSegment segment = new(_ => throw new InvalidOperationException(), (_, _) => Assert.Fail());
        for (int i = 0; i < 100; i++)
        {
            segment.Append(i == 20 ? Voice : Silence);
        }

        segment.Finish();
    }

    [Fact]
    public void LongSpeechFinalizesAtEightSecondsAndResetsForTheNextSegment()
    {
        List<int> finalSamples = [];
        SpeechSegment segment = new(samples => samples.Length.ToString(), (text, final) =>
        {
            if (final)
            {
                finalSamples.Add(int.Parse(text));
            }
        });

        for (int i = 0; i < 82; i++)
        {
            segment.Append(Voice);
        }

        segment.Finish();
        Assert.Equal([1_600 * 80, 1_600 * 2], finalSamples);
    }
}
