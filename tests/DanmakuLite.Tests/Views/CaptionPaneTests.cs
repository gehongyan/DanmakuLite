using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using DanmakuLite.Services.Captions;
using DanmakuLite.Translation;
using DanmakuLite.Views;
using DanmakuLite.Views.Captions;

namespace DanmakuLite.Tests.Views;

[Collection(nameof(WpfCollection))]
public sealed class CaptionPaneTests(WpfTestHost host)
{
    [Theory]
    [InlineData(true, "开启字幕")]
    [InlineData(false, "安装字幕模型")]
    [InlineData(true, "取消安装 FFmpeg")]
    public Task IdlePaneDelegatesToTheExistingCaptionAction(bool installed, string action) => host.RunAsync(() =>
    {
        SpeechController speech = new(() => installed, (_, _) => throw new InvalidOperationException(),
            (_, _, _) => throw new InvalidOperationException());
        CaptionPane pane = new();
        int requested = 0;
        pane.ToggleRequested += () => requested++;
        pane.Display(speech, action, TranslationMode.Off);
        Layout(pane);
        Assert.Equal(action, pane.ToggleAction.Content);
        Assert.True(pane.ToggleAction.IsEnabled);
        Assert.Equal(Visibility.Visible, pane.IdleHint.Visibility);
        Assert.Equal(Visibility.Collapsed, pane.CaptionRows.Visibility);
        Assert.Equal(Visibility.Collapsed, pane.Resume.Visibility);
        Assert.Null(pane.CaptionRows.Rows.ItemsSource);
        Assert.Equal(0, requested);
        Click(pane.ToggleAction);
        Assert.Equal(1, requested);
        Assert.False(speech.Installing || speech.Listening);
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ReviewUsesVirtualizedHistoryAndKeepsProviderAttributionInANarrowPane(bool google)
    {
        TranslationMode mode = google ? TranslationMode.Google : TranslationMode.Baidu;
        SpeechController speech = new(() => true, (_, _) => Task.CompletedTask, (_, emit, ct) =>
        {
            for (int i = 1; i <= 100; i++)
            {
                emit($"原文 {i}", true);
            }

            return Task.Delay(Timeout.Infinite, ct);
        });
        speech.ConfigureTranslation((_, _) => Task.FromResult("译文"), keepHistory: google);
        Task stream = Task.CompletedTask;
        try
        {
            await host.RunAsync(() =>
            {
                stream = speech.ListenAsync(10);
            });
            await host.RunAsync(() =>
            {
                CaptionPane pane = new();
                pane.Display(speech, "关闭字幕", mode);
                Layout(pane);
                ListBox rows = pane.CaptionRows.Rows;
                Assert.Same(speech.CaptionLines, rows.ItemsSource);
                Assert.True(VirtualizingPanel.GetIsVirtualizing(rows));
                Assert.Equal(VirtualizationMode.Recycling, VirtualizingPanel.GetVirtualizationMode(rows));
                Assert.Equal(Visibility.Collapsed, pane.IdleHint.Visibility);
                Assert.Equal(Visibility.Visible, pane.CaptionRows.Visibility);
                Assert.Equal("关闭字幕", pane.ToggleAction.Content);
                rows.RaiseEvent(new MouseWheelEventArgs(Mouse.PrimaryDevice, 0, 120)
                { RoutedEvent = Mouse.PreviewMouseWheelEvent });
                pane.Display(speech, "关闭字幕", mode);
                Layout(pane);
                Assert.True(pane.CaptionRows.Reviewing);
                Assert.Equal(Visibility.Visible, pane.Resume.Visibility);
                Assert.Equal(google ? Visibility.Visible : Visibility.Collapsed, pane.GoogleBadge.Visibility);
                if (google)
                {
                    Point end = pane.GoogleBadge.TranslatePoint(new Point(pane.GoogleBadge.ActualWidth, 0), pane);
                    Assert.True(end.X <= pane.Resume.TranslatePoint(default, pane).X + 1);
                }
                else
                {
                    Assert.Equal("百度 · 回看仅原文", pane.Status.Text);
                    Assert.Equal(TranslationWindow.BaiduCaptionNotice, pane.Status.ToolTip);
                    Assert.All(speech.CaptionLines, line => Assert.Null(line.Translation));
                }

                Click(pane.Resume);
                Assert.False(pane.CaptionRows.Reviewing);
                Assert.Equal(Visibility.Collapsed, pane.Resume.Visibility);
                pane.Reset();
                Assert.Null(rows.ItemsSource);
                Assert.Null(rows.DataContext);
                Assert.True(speech.Listening);
                Assert.Equal(100, speech.CaptionLines.Count);

                pane.Display(speech, "关闭字幕", mode);
                speech.Stop();
                pane.Display(speech, "开启字幕", mode);
                Assert.Equal(Visibility.Collapsed, pane.GoogleBadge.Visibility);
                Assert.Equal(Visibility.Visible, pane.IdleHint.Visibility);
                Assert.Null(rows.ItemsSource);
            });
        }
        finally
        {
            await host.RunAsync(speech.Stop);
            await stream.WaitAsync(TimeSpan.FromSeconds(5));
        }
    }

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

    private static void Layout(CaptionPane pane)
    {
        pane.Measure(new Size(244, 104));
        pane.Arrange(new Rect(0, 0, 244, 104));
        pane.UpdateLayout();
    }
}
