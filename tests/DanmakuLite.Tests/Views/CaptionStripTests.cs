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
    public async Task LongAndBilingualLinesUseTwoRowsOnlyInRegularChat(bool translate)
    {
        SpeechController speech = new(() => true, (_, _) => Task.CompletedTask, (_, report, token) =>
        {
            report("今天的第二首歌要送给还在路上的你，愿你一路顺风，明天见。", true);
            return Task.Delay(Timeout.Infinite, token);
        });
        if (translate)
        {
            speech.ConfigureTranslation((_, _) => Task.FromResult("晚安，明天见。"), keepHistory: true);
        }
        Task stream = Task.CompletedTask;
        try
        {
            await host.RunAsync(() => { stream = speech.ListenAsync(1); });
            await host.RunAsync(() =>
            {
                CaptionStrip bar = new();
                TranslationRoute route = new(TranslationMode.Baidu, ShowOriginal: true);
                bar.Prepare(speech, true);
                foreach (var (mini, compact) in new[] { (false, false), (true, false), (false, true), (false, false) })
                {
                    CaptionLayout layout = new(mini, compact, true, false);
                    bar.Display(layout, route, 336, 0);
                    bar.UpdateLayout();
                    bar.Measure(new Size(336, 80));
                    bar.Arrange(new Rect(0, 0, 336, bar.DesiredSize.Height));
                    bar.UpdateLayout();
                    Assert.Equal(layout.SingleLine ? 18 : 36, bar.CaptionText.ActualHeight);
                    Assert.Equal(layout.SingleLine ? 26 : 40, bar.ActualHeight);
                    Assert.Equal(mini ? new CornerRadius(15, 15, 0, 0) : default, bar.CaptionBackground.CornerRadius);
                    Assert.EndsWith("明天见。", bar.CaptionText.Text);
                    if (translate)
                    {
                        Assert.StartsWith("晚安，明天见。", bar.CaptionText.Text);
                    }
                }
            });
        }
        finally
        {
            await host.RunAsync(speech.Stop);
            await stream;
        }
    }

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
                double preferred = 0;
                bar.HeightRequested += height => preferred = height;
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
                    Assert.Equal(mini ? Visibility.Collapsed : Visibility.Visible, bar.HistoryGrip.Visibility);
                    if (!mini)
                    {
                        Assert.Equal(8, bar.HistoryGrip.ActualHeight);
                        Assert.Equal(136, bar.CaptionRows.Rows.ActualHeight);
                        DragDeltaEventArgs drag = new(0, 28) { RoutedEvent = Thumb.DragDeltaEvent };
                        bar.HistoryGrip.RaiseEvent(drag);
                        Assert.Equal(172, preferred);
                    }
                    Assert.Equal("百度 · 回看仅原文", bar.CaptionLabel.Text);
                    Assert.Same(speech.CaptionLines, bar.CaptionRows.Rows.ItemsSource);
                    Assert.True(VirtualizingPanel.GetIsVirtualizing(bar.CaptionRows.Rows));
                    Click(bar.ExpandCaptions);
                    Assert.False(bar.Expanded);
                    Assert.Equal(Visibility.Collapsed, bar.HistoryGrip.Visibility);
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
