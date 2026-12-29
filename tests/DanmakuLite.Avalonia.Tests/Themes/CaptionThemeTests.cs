using Avalonia.Automation;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Styling;
using DanmakuLite.Desktop.Shell;
using DanmakuLite.Desktop.Views.Feed;
using DanmakuLite.Desktop.Views.Tools;
using DanmakuLite.Desktop.Views.Workspace;
using DanmakuLite.Services.Captions;
using DanmakuLite.Translation;
using DanmakuLite.Views.Captions;
using CaptionHistory = DanmakuLite.Desktop.Views.Tools.CaptionHistory;

namespace DanmakuLite.Desktop.Tests.Themes;

[Collection(nameof(UiCollection))]
public sealed class CaptionThemeTests(UiHost ui)
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task LongAndBilingualLinesUseTwoRowsOnlyInRegularChat(bool translate) => ui.RunAsync(async () =>
    {
        using ClientContext context = new(true, 1024, 800, play: false);
        using ThemeHost host = new(new Border(), 336, 40);
        Window window = host.Window;
        DesktopActions desktop = new(window, _ => { }, true);
        SpeechController speech = new(() => true, (_, _) => Task.CompletedTask, (_, report, token) =>
        {
            report("今天的第二首歌要送给还在路上的你，愿你一路顺风，明天见。", true);
            return Task.Delay(Timeout.Infinite, token);
        });
        if (translate)
        {
            speech.ConfigureTranslation((_, _) => Task.FromResult("晚安，明天见。"), keepHistory: true);
        }
        FeedController feed = new(context, desktop, _ => { });
        RoomTools tools = new(context, desktop, speech, () => { });
        ChatWorkspace workspace = new(window, context.Settings, feed, tools, _ => { });
        CaptionStrip strip = new(speech, workspace, desktop)
        {
            Route = new TranslationRoute(TranslationMode.Baidu, ShowOriginal: true),
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top
        };
        window.Content = strip;
        Task session = speech.ListenAsync(1);
        try
        {
            await Flush(window);
            foreach (var (mini, compact) in new[] { (false, false), (true, false), (false, true), (false, false) })
            {
                CaptionLayout layout = new(mini, compact, true, false);
                strip.Update(layout, new Size(336, 448), false, false);
                await Flush(window);
                TextBlock line = Assert.Single(strip.GetVisualDescendants().OfType<TextBlock>(),
                    block => block.IsEffectivelyVisible && block.LineHeight == 18);
                UiHost.Render(window, $"caption-wrap-{translate}-{mini}-{compact}");
                Assert.Equal(layout.SingleLine ? 1 : 2, line.TextLayout.TextLines.Count);
                Assert.Equal(layout.SingleLine ? 18 : 36, line.Bounds.Height);
                Assert.Equal(layout.SingleLine ? 26 : 40, strip.Bounds.Height);
                Assert.EndsWith("明天见。", line.Text);
                if (translate)
                {
                    Assert.StartsWith("晚安，明天见。", line.Text);
                }
            }
        }
        finally
        {
            speech.Stop();
            await session;
            workspace.Close();
        }
    });

    [Fact]
    public Task HistoryFollowsTheBottomOfATallCaptionAndRespectsReview() => ui.RunAsync(async () =>
    {
        using ThemeHost host = new(new Border(), 268, 110);
        Window window = host.Window;
        DesktopActions desktop = new(window, _ => { }, true);
        Action<string, bool>? emit = null;
        SpeechController speech = new(() => true, (_, _) => Task.CompletedTask, (_, report, token) =>
        {
            emit = report;
            return Task.Delay(Timeout.Infinite, token);
        });
        CaptionHistory history = new(speech, desktop);
        window.Content = history;
        Task session = speech.ListenAsync(1);
        try
        {
            Assert.NotNull(emit);
            emit("开场。", true);
            emit(string.Concat(Enumerable.Repeat("一首写给每个还在路上的朋友的歌，", 12)) + "晚安。", true);
            await Flush(window);
            history.Display();
            await Flush(window);
            await Flush(window);
            ScrollViewer scroll = Assert.Single(history.GetVisualDescendants().OfType<ScrollViewer>());
            UiHost.Render(window, "captions-tall");
            Assert.True(scroll.Extent.Height > scroll.Viewport.Height);
            Assert.InRange(scroll.Extent.Height - scroll.Viewport.Height - scroll.Offset.Y, 0, 1);
            Assert.False(history.Reviewing);
            window.MouseWheel(host.Hover(history), new Vector(0, 1));
            await Flush(window);
            Assert.True(history.Reviewing);
            double offset = scroll.Offset.Y;
            emit("接下来是点歌时间。", true);
            await Flush(window);
            history.Display();
            await Flush(window);
            Assert.Equal(offset, scroll.Offset.Y);
            history.Resume();
            await Flush(window);
            await Flush(window);
            Assert.InRange(scroll.Extent.Height - scroll.Viewport.Height - scroll.Offset.Y, 0, 1);
            Assert.False(history.Reviewing);
        }
        finally
        {
            speech.Stop();
            await session;
        }
    });

    [Fact]
    public Task LiveStripStartsBelowTheHeaderBeforeStatisticsAndTabs() => ui.RunAsync(async () =>
    {
        MainWindow window = new(true, false);
        try
        {
            window.Show();
            await window.Ready;
            window.Shell.Captions.Toggle();
            await Flush(window);
            ChatPage page = window.Shell.Timeline;
            CaptionStrip strip = Assert.Single(page.GetVisualDescendants().OfType<CaptionStrip>());
            StatisticsStrip stats = Assert.Single(page.GetVisualDescendants().OfType<StatisticsStrip>());
            Assert.True(strip.IsEffectivelyVisible);
            Assert.Equal(0, strip.Bounds.Top);
            Assert.True(stats.IsEffectivelyVisible);
            Assert.Equal(strip.Bounds.Bottom, stats.Bounds.Top);
            UiHost.Render(window, "caption-top-split");

            window.Shell.ChangeMode();
            await Flush(window);
            Border tabs = page.Workspace.TabHost;
            Assert.True(tabs.Bounds.Height > 0);
            Assert.Equal(0, strip.Bounds.Top);
            Assert.Equal(strip.Bounds.Bottom, tabs.Bounds.Top);
            UiHost.Render(window, "caption-top-single");

            window.Shell.Captions.Toggle();
            await Flush(window);
            Assert.False(strip.IsVisible);
            Assert.Equal(0, tabs.Bounds.Top);
        }
        finally
        {
            window.Close();
        }
    });

    [Fact]
    public Task StripReviewsWholeStepsAndExpandsWithoutADuplicateToolbar() => ui.RunAsync(async () =>
    {
        using ClientContext context = new(true, 1024, 800, play: false);
        using ThemeHost host = new(new Border(), 390, 26);
        Window window = host.Window;
        DesktopActions desktop = new(window, _ => { }, true);
        SpeechController speech = new(() => true, (_, _) => Task.CompletedTask, (_, report, token) =>
        {
            report("欢迎来到今晚的听歌会。", true);
            report("下一首歌，送给还在路上的你。", true);
            report("谢谢大家陪我度过这个夜晚。", true);
            return Task.Delay(Timeout.Infinite, token);
        });
        FeedController feed = new(context, desktop, _ => { });
        RoomTools tools = new(context, desktop, speech, () => { });
        ChatWorkspace workspace = new(window, context.Settings, feed, tools, _ => { });
        CaptionStrip strip = new(speech, workspace, desktop);
        void Update() => strip.Update(new CaptionLayout(false, false, speech.Listening, speech.StreamError),
            new Size(390, 379), false, false);
        strip.LayoutRequested += Update;
        speech.Changed += Update;
        window.Content = strip;
        Task session = speech.ListenAsync(1);
        try
        {
            await Flush(window);
            Assert.Equal(3, speech.CaptionLines.Count);
            Assert.Equal(26, strip.Bounds.Height);
            UiHost.Render(window, "captions");
            Point at = host.Hover(strip);
            window.MouseWheel(at, new Vector(0, .5));
            Assert.Equal(0, speech.CaptionsBehind);
            window.MouseWheel(at, new Vector(0, .5));
            Assert.Equal(1, speech.CaptionsBehind);
            await Flush(window);
            await Click("回到实时字幕");
            Assert.Equal(0, speech.CaptionsBehind);
            await Click("展开字幕列表");
            window.Height = 170;
            window.MouseMove(new Point(0, 0));
            await Flush(window);
            Assert.True(strip.Expanded);
            ListBox history = Assert.Single(strip.GetVisualDescendants().OfType<ListBox>());
            Thumb grip = FindGrip(strip);
            Assert.Equal(144, strip.HistoryHeight);
            Assert.Equal(8, grip.Bounds.Height);
            Assert.Equal(144, history.Bounds.Height + grip.Bounds.Height);
            Assert.Single(strip.GetVisualDescendants().OfType<Button>(),
                button => AutomationProperties.GetName(button) == "关闭实时字幕");
            UiHost.Render(window, "captions-history");
            await Click("收起字幕列表");
            Assert.False(strip.Expanded);
            Assert.False(grip.IsVisible);
            Assert.Null(history.ItemsSource);
            window.Height = 208;
            CaptionsPane pane = new(speech, speech.Stop, desktop, () => TranslationMode.Off);
            window.Content = pane;
            window.MouseMove(new Point(0, 0));
            await Flush(window);
            UiHost.Render(window, "captions-pane");
            Button stop = Assert.Single(pane.GetVisualDescendants().OfType<Button>(), b => b.Content is "关闭字幕");
            Point point = host.Hover(stop);
            window.MouseDown(point, MouseButton.Left);
            window.MouseUp(point, MouseButton.Left);
            await Flush(window);
            Assert.False(speech.Listening);
            Assert.Contains(pane.GetVisualDescendants().OfType<TextBlock>(),
                t => t.Text == "字幕未开启" && t.IsEffectivelyVisible);
        }
        finally
        {
            speech.Stop();
            await session.WaitAsync(TimeSpan.FromSeconds(3));
            workspace.Close();
        }

        async Task Click(string label)
        {
            Button button = Assert.Single(strip.GetVisualDescendants().OfType<Button>(),
                b => AutomationProperties.GetName(b) == label);
            Point position = host.Hover(button);
            window.MouseDown(position, MouseButton.Left);
            window.MouseUp(position, MouseButton.Left);
            await Flush(window);
        }
    });

    [Fact]
    public Task LiveOnlyTranslationsDisappearOnTheNextSentenceAndDuringReview() => ui.RunAsync(async () =>
    {
        using ThemeHost host = new(new Border(), 390, 196);
        Window window = host.Window;
        DesktopActions desktop = new(window, _ => { }, true);
        Action<string, bool>? publish = null;
        SpeechController speech = new(() => true, (_, _) => Task.CompletedTask, (_, report, token) =>
        {
            publish = report;
            return Task.Delay(Timeout.Infinite, token);
        });
        speech.ConfigureTranslation((text, _) => Task.FromResult($"译文 {text}"), keepHistory: false);
        CaptionsPane pane = new(speech, speech.Stop, desktop, () => TranslationMode.Baidu);
        window.Content = pane;
        Task session = speech.ListenAsync(1);
        try
        {
            Assert.NotNull(publish);
            publish("第一句", true);
            await Flush(window);
            Assert.Equal("译文 第一句", Assert.Single(Translations()));
            publish("第二句", true);
            await Flush(window);
            Assert.Equal("译文 第二句", Assert.Single(Translations()));
            speech.ScrollCaptions(1);
            await Flush(window);
            Assert.Empty(Translations());
            Assert.All(speech.CaptionLines, line => Assert.Null(line.Translation));
            speech.ResumeCaptions();
            await Flush(window);
            Assert.Equal("译文 第二句", Assert.Single(Translations()));
        }
        finally
        {
            speech.Stop();
            await session.WaitAsync(TimeSpan.FromSeconds(3));
        }

        IEnumerable<string?> Translations() => pane.GetVisualDescendants().OfType<TextBlock>()
            .Where(t => t.IsEffectivelyVisible && t.Text?.StartsWith("译文 ", StringComparison.Ordinal) == true)
            .Select(t => t.Text);
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task ShortChatResizesForHistoryThenRestoresAfterSettingsAndMini(bool viewer) => ui.RunAsync(async () =>
    {
        MainWindow window = new(true, false);
        try
        {
            window.Show();
            await window.Ready;
            window.Width = 336;
            window.Height = 216;
            await Flush(window);
            if (viewer)
            {
                window.Shell.ChangeMode();
            }
            window.Shell.Captions.Toggle();
            await Flush(window);
            CaptionStrip strip = Assert.Single(window.GetVisualDescendants().OfType<CaptionStrip>());
            Border tabs = window.Shell.Timeline.Workspace.TabHost;
            Assert.Equal(0, tabs.Bounds.Height);
            for (int i = 0; i < 4; i++)
            {
                Button button = Assert.Single(strip.GetVisualDescendants().OfType<Button>(),
                    b => AutomationProperties.GetName(b) is "展开字幕列表" or "收起字幕列表");
                button.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
                await Flush(window);
                Assert.Equal(i % 2 == 0, strip.Expanded);
                Assert.Equal(0, strip.Bounds.Top);
                Assert.Equal(i % 2 == 0, window.ClientSize.Height > 300);
                Assert.Equal(216, window.Context.Settings.Height);
                Assert.Equal(0, tabs.Bounds.Height);
                Assert.True(window.Shell.Timeline.Composer.Bounds.Height > 30);
                if (i == 0)
                {
                    UiHost.Render(window, $"caption-top-expanded-{viewer}");
                    window.Shell.Navigate(Screen.Settings);
                    await Flush(window);
                    Assert.Equal(298, window.MinHeight);
                    window.Shell.Back();
                    await Flush(window);
                    Assert.True(window.MinHeight >= 308);
                }
            }
            window.Shell.Show(Screen.Chat, true);
            await Flush(window);
            Assert.Equal(54, window.MinHeight);
            strip.ToggleHistory();
            await Flush(window);
            Assert.True(strip.Expanded);
            window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
            window.KeyReleaseQwerty(PhysicalKey.Escape, RawInputModifiers.None);
            await Flush(window);
            Assert.False(strip.Expanded);
            Assert.True(window.Shell.Mini);
            window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
            window.KeyReleaseQwerty(PhysicalKey.Escape, RawInputModifiers.None);
            await Flush(window);
            Assert.False(window.Shell.Mini);
            window.Shell.Captions.Toggle();
            await Flush(window);
            Assert.Equal(216, window.ClientSize.Height);
            Assert.Equal(160, window.MinHeight);
        }
        finally
        {
            window.Close();
        }
    });

    [Fact]
    public Task ExpandingTemporarilyRaisesTheStyledMinimumWithoutSavingIt() => ui.Run(() =>
    {
        using ThemeHost host = new(new Border(), 316, 216);
        Window window = host.Window;
        window.Styles.Add(new Style(x => x.OfType<Window>())
        {
            Setters = { new Setter(Window.MinHeightProperty, 193d) }
        });
        AppSettings settings = new() { Height = 216, Width = 316 };
        WindowPlacement placement = new(window, settings);
        placement.Arrange(Screen.Chat, mini: false);
        window.UpdateLayout();
        Assert.Equal(193, window.MinHeight);
        for (int i = 0; i < 10; i++)
        {
            placement.SetCaptionMinimum(364);
            window.UpdateLayout();
            Assert.Equal(364, window.MinHeight);
            Assert.Equal(364, window.Height);
            placement.Record();
            Assert.Equal(216, settings.Height);
            placement.SetCaptionMinimum(0);
            window.UpdateLayout();
            Assert.Equal(193, window.MinHeight);
            Assert.Equal(216, window.Height);
        }
    });

    [Fact]
    public Task HistoryGripAcceptsDragAndKeysAndKeepsItsPreferenceWhenSpaceShrinks() => ui.RunAsync(async () =>
    {
        MainWindow window = new(true, false);
        try
        {
            window.Show();
            await window.Ready;
            window.Height = 720;
            await Flush(window);
            window.Shell.Captions.Toggle();
            await Flush(window);
            CaptionStrip strip = Assert.Single(window.GetVisualDescendants().OfType<CaptionStrip>());
            strip.ToggleHistory();
            await Flush(window);
            Thumb grip = FindGrip(strip);
            Assert.True(grip.IsEffectivelyVisible);
            Assert.Equal(240, strip.HistoryHeight);
            Point start = grip.TranslatePoint(new Point(grip.Bounds.Width / 2, 4), window)!.Value;
            Point end = start + new Vector(0, 48);
            window.MouseMove(start);
            window.MouseDown(start, MouseButton.Left);
            window.MouseMove(start + new Vector(0, 30), RawInputModifiers.LeftMouseButton);
            await Flush(window);
            Assert.Equal(270, strip.HistoryHeight);
            window.MouseMove(end, RawInputModifiers.LeftMouseButton);
            window.MouseUp(end, MouseButton.Left);
            await Flush(window);
            Assert.Equal(288, strip.HistoryHeight);
            Assert.Equal(288, window.Context.Settings.CaptionHistoryHeight);
            Assert.Equal(720, window.ClientSize.Height);
            UiHost.Render(window, "caption-resized");
            window.Height = 380;
            await Flush(window);
            Assert.InRange(strip.HistoryHeight, 44, 200);
            Assert.Equal(288, window.Context.Settings.CaptionHistoryHeight);
            Assert.True(window.Shell.Timeline.Composer.Bounds.Height > 30);
            window.Height = 720;
            await Flush(window);
            Assert.Equal(288, strip.HistoryHeight);
            Assert.True(grip.Focus());
            window.KeyPressQwerty(PhysicalKey.ArrowUp, RawInputModifiers.None);
            window.KeyReleaseQwerty(PhysicalKey.ArrowUp, RawInputModifiers.None);
            await Flush(window);
            Assert.Equal(284, strip.HistoryHeight);
            window.KeyPressQwerty(PhysicalKey.Home, RawInputModifiers.None);
            window.KeyReleaseQwerty(PhysicalKey.Home, RawInputModifiers.None);
            await Flush(window);
            Assert.Equal(240, strip.HistoryHeight);
            Assert.Equal(0, window.Context.Settings.CaptionHistoryHeight);
        }
        finally
        {
            window.Close();
        }
    });

    private static Thumb FindGrip(CaptionStrip strip) =>
        Assert.Single(strip.GetVisualDescendants().OfType<Thumb>(), t => AutomationProperties.GetName(t) == "调整字幕高度");

    private static async Task Flush(Window window)
    {
        window.UpdateLayout();
        await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
        window.UpdateLayout();
    }
}
