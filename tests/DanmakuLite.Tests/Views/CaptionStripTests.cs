using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using DanmakuLite.Services.Captions;
using DanmakuLite.Translation;
using DanmakuLite.Views.Captions;

namespace DanmakuLite.Tests.Views;

[Collection(nameof(WpfCollection))]
public sealed class CaptionStripTests(WpfTestHost host)
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ExpansionAttachesOnlyAfterSizingAndCollapseDetachesImmediately(bool mini)
    {
        SpeechController speech = new(() => true, (_, _) => Task.CompletedTask, (_, emit, token) =>
        {
            for (int index = 1; index <= 40; index++)
            {
                emit($"第 {index} 句", true);
            }

            return Task.Delay(Timeout.Infinite, token);
        });
        Task stream = Task.CompletedTask;
        try
        {
            await host.RunAsync(() =>
            {
                stream = speech.ListenAsync(100);
            });
            await host.RunAsync(() =>
            {
                CaptionStrip bar = new();
                CaptionLayout layout = new(mini, false, true, false);
                TranslationRoute translation = new(TranslationMode.Baidu);
                bar.Prepare(speech, true);
                bar.Display(layout, translation, 336, 0);
                Assert.Equal("第 40 句", bar.CaptionText.Text);
                for (int iteration = 0; iteration < 12; iteration++)
                {
                    Click(bar.ExpandCaptions);
                    Assert.True(bar.Expanded);
                    Assert.Null(bar.CaptionRows.Rows.ItemsSource);
                    bar.Prepare(speech, true);
                    bar.Display(layout, translation, 336, 144);
                    bar.Measure(new Size(336, 230));
                    bar.Arrange(new Rect(0, 0, 336, 230));
                    bar.UpdateLayout();
                    Assert.Equal(144, bar.CaptionRows.Height);
                    Assert.Equal("百度 · 回看仅原文", bar.CaptionLabel.Text);
                    Assert.Same(speech.CaptionLines, bar.CaptionRows.Rows.ItemsSource);
                    Assert.True(VirtualizingPanel.GetIsVirtualizing(bar.CaptionRows.Rows));
                    Click(bar.ExpandCaptions);
                    Assert.False(bar.Expanded);
                    Assert.Null(bar.CaptionRows.Rows.ItemsSource);
                }

                bar.ToggleList();
                bar.Display(layout, translation, 336, 144);
                bar.Prepare(speech, false);
                Assert.False(bar.Expanded);
                Assert.Null(bar.CaptionRows.Rows.ItemsSource);
            });
        }
        finally
        {
            await host.RunAsync(speech.Stop);
            await stream;
        }
    }

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
}
