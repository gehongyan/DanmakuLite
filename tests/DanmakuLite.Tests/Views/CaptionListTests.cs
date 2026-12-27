using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using DanmakuLite.Controls;
using DanmakuLite.Services.Captions;
using DanmakuLite.Views;

namespace DanmakuLite.Tests.Views;

[Collection(nameof(WpfCollection))]
public sealed class CaptionListTests(WpfTestHost host)
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RevisionsAndTranslationsShareOneRowAndResetDetachesTheList(bool keepHistory)
    {
        Action<string, bool> emit = null!;
        SpeechController speech = new(() => true, (_, _) => Task.CompletedTask, (_, report, ct) =>
        {
            emit = report;
            return Task.Delay(Timeout.Infinite, ct);
        });
        speech.ConfigureTranslation((_, _) => Task.FromResult("译文"), keepHistory);
        CaptionList view = null!;
        Task stream = Task.CompletedTask;
        try
        {
            await host.RunAsync(() =>
            {
                view = new CaptionList();
                stream = speech.ListenAsync(10);
                view.Display(speech);
                Assert.Equal(Visibility.Visible, view.Empty.Visibility);
                emit("识", false);
                emit("识别中", false);
            });
            await host.RunAsync(() =>
            {
                view.Display(speech);
                Layout(view);
                Assert.Equal(Visibility.Collapsed, view.Empty.Visibility);
                Assert.Single(view.Rows.Items.Cast<CaptionLine>());
                Assert.Equal(["识别中"], Texts(view.Rows));
                emit("原文", true);
            });
            await host.RunAsync(() =>
            {
                view.Display(speech);
                Layout(view);
                Assert.Single(view.Rows.Items.Cast<CaptionLine>());
                Assert.Equal(["原文", "译文"], Texts(view.Rows));
                emit("下一句", false);
            });
            await host.RunAsync(() =>
            {
                view.Display(speech);
                Layout(view);
                string[] expected = keepHistory ? ["原文", "译文", "下一句"] : ["原文", "下一句"];
                Assert.Equal(expected, Texts(view.Rows));
                view.Reset();
                Layout(view);
                Assert.Empty(view.Rows.Items);
                Assert.Empty(Texts(view.Rows));
                Assert.Equal(2, speech.CaptionLines.Count);
            });
        }
        finally
        {
            await host.RunAsync(speech.Stop);
            await stream.WaitAsync(TimeSpan.FromSeconds(5));
        }
    }

    [Fact]
    public async Task ScrollingUpPausesFollowingUntilResume()
    {
        SpeechController speech = new(() => true, (_, _) => Task.CompletedTask, (_, report, ct) =>
        {
            for (int i = 1; i <= 20; i++)
            {
                report($"第{i}句", true);
            }

            return Task.Delay(Timeout.Infinite, ct);
        });
        Task stream = Task.CompletedTask;
        try
        {
            await host.RunAsync(() =>
            {
                stream = speech.ListenAsync(10);
            });
            await host.RunAsync(() =>
            {
                CaptionList view = new();
                view.Display(speech);
                Layout(view);
                Assert.False(view.Reviewing);
                view.Rows.RaiseEvent(new MouseWheelEventArgs(Mouse.PrimaryDevice, 0, 120)
                { RoutedEvent = Mouse.PreviewMouseWheelEvent });
                Assert.True(view.Reviewing);
                view.Resume();
                Assert.False(view.Reviewing);
                view.Reset();
            });
        }
        finally
        {
            await host.RunAsync(speech.Stop);
            await stream.WaitAsync(TimeSpan.FromSeconds(5));
        }
    }

    private static void Layout(CaptionList view)
    {
        view.Measure(new Size(240, 120));
        view.Arrange(new Rect(0, 0, 240, 120));
        view.UpdateLayout();
    }

    private static IEnumerable<string> Texts(DependencyObject node)
    {
        if (node is UIElement { Visibility: not Visibility.Visible } or TranslationMark)
        {
            yield break;
        }

        if (node is TextBlock text)
        {
            yield return text.Text;
        }

        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
        {
            foreach (string value in Texts(VisualTreeHelper.GetChild(node, i)))
            {
                yield return value;
            }
        }
    }
}
