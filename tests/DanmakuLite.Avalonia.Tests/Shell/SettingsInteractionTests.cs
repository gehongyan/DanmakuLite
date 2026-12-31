using Avalonia.Automation;
using Avalonia.Input;
using Avalonia.Interactivity;
using DanmakuLite.Desktop.Controls;
using DanmakuLite.Desktop.Views.Settings;
using DanmakuLite.Desktop.Views.Tools;
using DanmakuLite.Models.Layout;
using DanmakuLite.Translation;
using DanmakuLite.Updates;
using DanmakuLite.ViewModels.Settings;

namespace DanmakuLite.Desktop.Tests.Shell;

[Collection(nameof(UiCollection))]
public sealed class SettingsInteractionTests(UiHost ui)
{
    [Fact]
    public Task HistoryShrinksImmediatelyAndKeepsThePerCategoryChoiceInSettings() => ui.RunAsync(async () =>
    {
        MainWindow window = new(true, false);
        try
        {
            window.Show();
            await window.Ready;
            var shell = window.Shell;
            MessageTimeline timeline = shell.Timeline.Feed.Timeline;
            timeline.Accept(new LiveMessage(MessageKind.Gift, "观众", "鲜花", DateTimeOffset.Now, "test-gift"));
            for (int i = 0; i < 600; i++)
            {
                timeline.Accept(new LiveMessage(MessageKind.Chat, "观众", "文字", DateTimeOffset.Now));
            }
            Assert.Equal(500, timeline.ReadActivity().Count);
            shell.Settings.HistoryLimit = 200;
            shell.ApplySettings();
            Assert.Equal(200, timeline.ReadActivity().Count);
            Assert.Contains(timeline.Read(MessageKind.Gift), row => row.Message.Id == "test-gift");
            shell.Navigate(Screen.Settings);
            await Flush(window);
            Button reserve = window.GetVisualDescendants().OfType<Button>()
                .Single(button => AutomationProperties.GetName(button) == "每类保留");
            reserve.BringIntoView();
            await Flush(window);
            Assert.Contains(reserve.GetVisualDescendants().OfType<TextBlock>(), text => text.Text == "50 条");
            Assert.Equal(50, shell.Settings.HistoryMinimum);
        }
        finally
        {
            window.Close();
        }
    });

    [Fact]
    public Task PerformanceControlsFormOneSectionAboveUpdatesAtBothWidths() => ui.RunAsync(async () =>
    {
        MainWindow window = new(true, false);
        try
        {
            window.Show();
            await window.Ready;
            window.Shell.Navigate(Screen.Settings);
            foreach (int width in new[] { 826, 338, 826 })
            {
                window.Width = width;
                await Flush(window);
                PerformanceSection section = Assert.Single(window.GetVisualDescendants().OfType<PerformanceSection>());
                Button[] buttons = section.GetVisualDescendants().OfType<Button>().ToArray();
                Button open = buttons.Single(button => Equals(button.Content, "实时诊断"));
                Button total = buttons.Single(button => AutomationProperties.GetName(button) == "消息历史上限");
                Button minimum = buttons.Single(button => AutomationProperties.GetName(button) == "每类保留");
                Button clear = buttons.Single(button => Equals(button.Content, "清除缓存"));
                TextBlock update = window.GetVisualDescendants().OfType<TextBlock>()
                    .Single(text => text.Text == "更新与关于");
                Assert.True(open.TranslatePoint(default, total)!.Value.Y < 0);
                Assert.True(minimum.TranslatePoint(default, clear)!.Value.Y < 0);
                Assert.True(clear.TranslatePoint(default, update)!.Value.Y < 0);
                Point offset = minimum.TranslatePoint(default, total)!.Value;
                Assert.InRange(Math.Abs(total.Bounds.Width - minimum.Bounds.Width), 0, 1);
                Assert.True(width == 826 ? offset.X > total.Bounds.Width : offset.Y > total.Bounds.Height);
            }
        }
        finally
        {
            window.Close();
        }
    });

    [Fact]
    public Task ChannelPickerRequiresExplicitApplyAndResetsOnReopen() => ui.RunAsync(() =>
    {
        List<UpdateChannel> requests = [];
        UpdateWorkflow workflow = new(
            (_, _, _) => throw new InvalidOperationException("不应自动联网"),
            (_, _, _, _, _) => throw new InvalidOperationException(),
            (_, _, _) => throw new InvalidOperationException(),
            _ => throw new InvalidOperationException());
        Control panel = AboutSection.ChannelPicker(requests.Add, workflow);
        Assert.False(panel.IsVisible);
        panel.IsVisible = true;
        SegmentPicker[] groups = panel.GetVisualDescendants().OfType<SegmentPicker>().ToArray();
        Assert.Equal(3, groups.Length);
        Button apply = panel.GetVisualDescendants().OfType<Button>().Single(button => Equals(button.Content, "切换通道"));
        Assert.False(apply.IsEnabled);
        Assert.Equal(0, groups[0].SelectedIndex);
        groups[0][1].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert.Equal(UpdateSource.Domestic, workflow.Source);
        Assert.False(apply.IsEnabled);
        groups[1][1].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        groups[2][1].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert.True(apply.IsEnabled);
        Assert.Empty(requests);
        apply.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert.Same(UpdateChannel.AvaloniaStandalone, Assert.Single(requests));
        panel.IsVisible = false;
        panel.IsVisible = true;
        Assert.False(apply.IsEnabled);
        Assert.Equal(1, groups[0].SelectedIndex);
        Assert.All(groups.Skip(1), group => Assert.Equal(0, group.SelectedIndex));
        workflow.SelectSource(UpdateSource.GitHub);
        Assert.Equal(0, groups[0].SelectedIndex);
        return Task.CompletedTask;
    });

    [Fact]
    public Task SourceFailureOnlyRetriesOnConsentAndRefreshesThePicker() => ui.RunAsync(async () =>
    {
        List<UpdateSource> checks = [];
        UpdateWorkflow workflow = new((source, _, _) =>
        {
            checks.Add(source);
            return source == UpdateSource.GitHub
                ? throw new UpdateSourceException("更新源不可用")
                : Task.FromResult<UpdateRelease?>(null);
        }, (_, _, _, _, _) => throw new InvalidOperationException(),
            (_, _, _) => throw new InvalidOperationException(), _ => throw new InvalidOperationException());
        Control panel = AboutSection.SourceRetry(workflow, default);
        Control settings = AboutSection.ChannelPicker(_ => throw new InvalidOperationException(), workflow);
        settings.IsVisible = true;
        SegmentPicker sources = settings.GetVisualDescendants().OfType<SegmentPicker>().First();
        Assert.False(panel.IsVisible);
        await workflow.RunAsync(false, true, default);
        Assert.True(panel.IsVisible);
        Assert.Contains("国内镜像", panel.GetVisualDescendants().OfType<TextBlock>().First().Text);
        Button[] buttons = panel.GetVisualDescendants().OfType<Button>().ToArray();
        Button cancel = buttons.Single(button => Equals(button.Content, "取消"));
        Button retry = buttons.Single(button => Equals(button.Content, "切换并重试"));
        cancel.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert.False(panel.IsVisible);
        Assert.Equal([UpdateSource.GitHub], checks);
        Assert.Equal(0, sources.SelectedIndex);
        await workflow.RunAsync(true, false, default);
        retry.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert.Equal([UpdateSource.GitHub, UpdateSource.GitHub, UpdateSource.Domestic], checks);
        Assert.False(panel.IsVisible);
        Assert.Equal(1, sources.SelectedIndex);
    });

    [Fact]
    public Task ImageCacheActionUpdatesUsageAndStaysUnavailableInDemo() => ui.RunAsync(async () =>
    {
        Grid demo = PerformanceSection.ImageCacheRow(null);
        Assert.False(Assert.Single(demo.Children.OfType<Button>()).IsEnabled);

        ImageCacheViewModel cache = new(_ => Task.FromResult(0L), _ => Task.FromResult(0L));
        Grid row = PerformanceSection.ImageCacheRow(cache);
        await cache.RefreshAsync();
        Button clear = Assert.Single(row.Children.OfType<Button>());
        Assert.Equal("清除缓存", clear.Content);
        Assert.Equal(ImageCacheViewModel.Help, ToolTip.GetTip(clear));
        TextBlock status = Assert.Single(row.Children.OfType<TextBlock>(), item => item.Text == "0 B");
        Assert.True(clear.IsEnabled);
        clear.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert.Equal("已清除 · 0 B", status.Text);
        Assert.True(clear.IsEnabled);
    });

    [Theory]
    [InlineData(Key.A, KeyModifiers.Control | KeyModifiers.Alt, "Ctrl+Alt+A")]
    [InlineData(Key.F8, KeyModifiers.None, "F8")]
    [InlineData(Key.F12, KeyModifiers.None, "")]
    [InlineData(Key.D1, KeyModifiers.Control, "Ctrl+1")]
    [InlineData(Key.A, KeyModifiers.Meta, "")]
    [InlineData(Key.Delete, KeyModifiers.Control | KeyModifiers.Alt, "")]
    [InlineData(Key.Space, KeyModifiers.Alt, "")]
    [InlineData(Key.F4, KeyModifiers.Alt, "")]
    [InlineData(Key.J, KeyModifiers.Shift, "")]
    public void HotKeysRespectSharedRules(Key key, KeyModifiers modifiers, string expected)
    {
        Assert.Equal(expected.Length != 0, HotKeyEditor.TryParse(key, modifiers, out string result));
        Assert.Equal(expected, result);
    }

    [Fact]
    public Task SubscriptionEditorsAreLazyAndApplyToTheActiveMode() => ui.RunAsync(async () =>
    {
        MainWindow window = new(true, false);
        try
        {
            window.Show();
            await window.Ready;
            window.Shell.Navigate(Screen.Settings);
            await Flush(window);
            Assert.DoesNotContain(Boxes(), box => Equals(box.Content, "普通文字弹幕"));
            foreach (Disclosure section in window.GetVisualDescendants().OfType<Disclosure>().ToArray())
            {
                section.Toggle();
                await Flush(window);
            }
            var labels = Boxes().Select(box => box.Content as string).ToHashSet();
            foreach (LiveEventKind kind in Enum.GetValues<LiveEventKind>().Where(LiveEventOptions.IsConfigurable))
            {
                Assert.Contains(LiveEventOptions.Label(kind), labels);
            }
            CheckBox chat = Boxes().Single(box => Equals(box.Content, "普通文字弹幕"));
            Assert.True(chat.IsChecked);
            chat.IsChecked = false;
            Assert.False(window.Context.Settings.IsEventVisible(LiveEventKind.Chat));
            CheckBox pin = Boxes().Single(box => Equals(box.Content, "消息置顶"));
            pin.IsChecked = false;
            Assert.False(window.Context.Settings.ShowMessagePins);
            UiHost.Render(window, "preferences-expanded");
            window.Shell.ChangeMode();
            Assert.True(window.Context.Settings.IsEventVisible(LiveEventKind.Chat));
            window.Shell.ChangeMode();
            Assert.False(window.Context.Settings.IsEventVisible(LiveEventKind.Chat));
            Assert.False(window.Context.Settings.ShowMessagePins);
            window.Shell.Back();
            await Flush(window);
            Assert.Contains(window.Shell.Timeline.Feed.Panes, pane => pane.Feed.Items.Count > 0);
            Assert.DoesNotContain(window.Shell.Timeline.Feed.Panes.SelectMany(pane => pane.Feed.Items),
                line => line.Entry.Message.Category == LiveEventKind.Chat);
        }
        finally
        {
            window.Close();
        }

        IEnumerable<CheckBox> Boxes() => window.GetVisualDescendants().OfType<CheckBox>();
    });

    [Fact]
    public Task ColorValidationAndTranslationProviderChangesStayLocal() => ui.RunAsync(async () =>
    {
        MainWindow window = new(true, false);
        try
        {
            window.Show();
            await window.Ready;
            window.Shell.Navigate(Screen.Settings);
            await Flush(window);
            ColorEditor editor = new(false, ThemeColors.Default, ThemeColors.Default);
            Task<bool> editing = editor.EditAsync(window);
            Window colors = Assert.Single(window.OwnedWindows);
            await Flush(colors);
            TextBox input = colors.GetVisualDescendants().OfType<TextBox>().First();
            input.Text = "not-hex";
            Click(colors, "保存");
            Assert.False(editing.IsCompleted);
            input.Text = "2c415d";
            UiHost.Render(colors, "color-editor");
            Click(colors, "保存");
            Assert.True(await editing);
            Assert.Equal("#2C415D", editor.Dark.Background);
            foreach (TranslationArea area in Enum.GetValues<TranslationArea>())
            {
                TranslationEditor translation = new(window.Shell, area);
                Task<TranslationProfile?> result = translation.EditAsync();
                Window dialog = Assert.Single(window.OwnedWindows);
                await Flush(dialog);
                foreach (TranslationMode mode in Enum.GetValues<TranslationMode>())
                {
                    Click(dialog, TranslationEditor.Name(mode));
                    await Flush(dialog);
                    Assert.DoesNotContain(dialog.GetVisualDescendants().OfType<Button>(), button =>
                        button.IsEffectivelyEnabled && button.Content is "刷新列表" or "下载模型" or "测试翻译");
                    if (area == TranslationArea.Draft && mode == TranslationMode.OpenAi)
                    {
                        UiHost.Render(dialog, "translation");
                    }
                }
                dialog.Close();
                Assert.Null(await result);
            }
            Assert.Null(window.Context.Store);
            Assert.Null(window.Context.Client);
        }
        finally
        {
            window.Close();
        }
    });

    [Fact]
    public Task ToolPanelsCanBeSelectedAndReturnToChat() => ui.RunAsync(async () =>
    {
        MainWindow window = new(true, false);
        try
        {
            window.Show();
            await window.Ready;
            window.Context.Settings.SwitchPreset(DisplayPreset.Viewer);
            window.Shell.ApplySettings();
            window.Width = 432;
            await Flush(window);
            var workspace = window.Shell.Timeline.Workspace;
            Assert.False(workspace.Split);
            foreach (FeedGroup group in new[] { FeedGroup.Rank, FeedGroup.GuardMembers, FeedGroup.Captions })
            {
                MenuItem add = workspace.Menu(group).OfType<MenuItem>().First(item =>
                    item.Header as string is "启用高能榜并添加" or "移入独立标签");
                add.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                await Flush(window);
                Assert.Equal(group, workspace.Choice);
                if (group == FeedGroup.Captions)
                {
                    window.Shell.Captions.Toggle();
                    await Flush(window);
                    Assert.True(window.Shell.Speech.Listening);
                }
                else
                {
                    await WaitForMembers(window);
                }
                UiHost.Render(window, $"tool-{group}");
            }
            workspace.Select(FeedGroup.Chat);
            await Flush(window);
            Assert.True(window.Shell.Speech.Listening);
            window.Shell.Captions.Toggle();
            Assert.False(window.Shell.Speech.Listening);
        }
        finally
        {
            window.Close();
        }
    });

    [Fact]
    public Task ToolbarChangesAlsoUpdateOpenSettingsAndFloatingWindows() => ui.RunAsync(async () =>
    {
        MainWindow window = new(true, false);
        try
        {
            window.Show();
            await window.Ready;
            await Flush(window);
            var shell = window.Shell;
            var workspace = shell.Timeline.Workspace;
            workspace.OpenFloating(Assert.IsType<WorkspaceLayout>(workspace.Current), FeedGroup.SuperChat);
            await Flush(window);
            Assert.False(Assert.Single(workspace.Windows).Topmost);
            shell.Commands.Invoke(ToolbarAction.Pin, shell.Header);
            Assert.True(Assert.Single(workspace.Windows).Topmost);
            shell.Navigate(Screen.Settings);
            await Flush(window);

            CheckBox Find(string label) => window.GetVisualDescendants().OfType<CheckBox>()
                .Single(box => Equals(box.Content, label));

            Assert.True(Find("窗口置顶").IsChecked);
            shell.Commands.Invoke(ToolbarAction.Pin, shell.Header);
            shell.Commands.Invoke(ToolbarAction.Composer, shell.Header);
            shell.Commands.Invoke(ToolbarAction.OnlyUnread, shell.Header);
            Assert.False(Find("窗口置顶").IsChecked);
            var input = window.GetVisualDescendants().OfType<Disclosure>()
                .Single(section => section.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == "弹幕输入"));
            input.Toggle();
            Assert.False(Find("发送框").IsChecked);
            Find("点赞按钮").IsChecked = false;
            Find("粉丝灯牌").IsChecked = false;
            Assert.False(shell.Settings.Composer.Like);
            Assert.False(shell.Settings.Composer.Medal);
            Assert.True(shell.Settings.Composer.Style);
            Assert.True(Find("仅看未读").IsChecked);

            Click(window, "单栏");
            Assert.NotNull(shell.Settings.ChatLayout.Workspace);
            Click(window, "分栏");
            ChooseLayout(window, "恢复自动分栏");
            Window dialog = Assert.Single(window.OwnedWindows, w => w.IsVisible);
            await Flush(dialog);
            Click(dialog, "恢复");
            await Flush(window);
            Assert.Null(shell.Settings.ChatLayout.Workspace);
            Assert.True(shell.Settings.OnlyUnread);
            Assert.False(shell.Settings.ShowComposer);
            ChooseLayout(window, "三栏");
            Assert.Equal(3, shell.Settings.ChatLayout.Columns);
        }
        finally
        {
            window.Close();
        }
    });

    [Fact]
    public Task MiniResizeEdgesOnlyMoveTheExpandedListAndKeepTheComposerAnchored() => ui.RunAsync(async () =>
    {
        MainWindow window = new(true, false);
        try
        {
            window.Show();
            await window.Ready;
            await Flush(window);
            Size original = window.ClientSize;
            var shell = window.Shell;
            shell.Settings.CaptionHistoryHeight = 132;
            shell.Show(Screen.Chat, true);
            shell.Captions.Toggle();
            await Flush(window);
            var strip = Assert.Single(window.GetVisualDescendants().OfType<CaptionStrip>());
            var input = shell.Timeline.Composer;
            double inputHeight = input.Bounds.Height;
            double BottomInset() =>
                window.ClientSize.Height - input.TranslatePoint(new Point(0, input.Bounds.Height), window)!.Value.Y;
            double inset = BottomInset();
            Assert.Null(window.ResizeEdge(new Point(100, 2)));
            Assert.Equal(WindowEdge.West, window.ResizeEdge(new Point(2, 40)));
            strip.ToggleHistory();
            await Flush(window);
            Assert.Equal(SizeToContent.Manual, window.SizeToContent);
            Assert.Equal(124, window.MinHeight);
            Assert.Equal(WindowEdge.North, window.ResizeEdge(new Point(100, 2)));
            Assert.Equal(WindowEdge.South, window.ResizeEdge(new Point(100, 222)));
            Assert.Equal(WindowEdge.SouthEast, window.ResizeEdge(new Point(window.ClientSize.Width - 3, 222)));

            foreach (double height in new double[] { 310, 151, 124, 256 })
            {
                window.ResizeMiniHistory(height, userResize: true);
                window.Height = height;
                await Flush(window);
                Assert.Equal(height - 80, strip.HistoryHeight);
                Assert.Equal(height - 80, shell.Settings.MiniCaptionHistoryHeight);
                Assert.Equal(132, shell.Settings.CaptionHistoryHeight);
                Assert.Equal(original.Height, shell.Settings.Height);
                Assert.Equal(inputHeight, input.Bounds.Height);
                Assert.Equal(inset, BottomInset());
            }
            UiHost.Render(window, "mini-captions-dragged");
            window.Height = 210;
            await Flush(window);
            Assert.Equal(130, strip.HistoryHeight);
            Assert.Equal(176, shell.Settings.MiniCaptionHistoryHeight);
            strip.ToggleHistory();
            await Flush(window);
            Assert.Equal(80, window.ClientSize.Height);
            Assert.Equal(SizeToContent.Height, window.SizeToContent);
            Assert.Null(window.ResizeEdge(new Point(100, 78)));
            strip.ToggleHistory();
            await Flush(window);
            Assert.Equal(256, window.ClientSize.Height);
            shell.Back();
            await Flush(window);
            Assert.Equal(original, window.ClientSize);
            strip.ToggleHistory();
            await Flush(window);
            Assert.Equal(132, strip.HistoryHeight);
        }
        finally
        {
            window.Close();
        }
    });

    [Fact]
    public Task MiniModeFitsLiveCaptionsAndRestoresOriginalWindow() => ui.RunAsync(async () =>
    {
        MainWindow window = new(true, false);
        try
        {
            window.Show();
            await window.Ready;
            await Flush(window);
            var shell = window.Shell;
            Size normal = window.ClientSize;
            shell.Show(Screen.Chat, true);
            await Flush(window);
            double collapsed = window.ClientSize.Height;
            shell.Captions.Toggle();
            await Flush(window);
            Assert.True(shell.Speech.Listening);
            var strip = Assert.Single(window.GetVisualDescendants().OfType<CaptionStrip>());
            Assert.True(strip.IsEffectivelyVisible);
            Assert.Equal(0, strip.Bounds.Top);
            Assert.Equal(window.ClientSize.Width - 2, strip.Bounds.Width);
            Assert.True(window.ClientSize.Height > collapsed);
            Assert.True(shell.Timeline.Composer.IsEffectivelyVisible);
            UiHost.Render(window, "mini-captions");
            double singleLine = window.ClientSize.Height;
            Assert.Equal(80, singleLine);
            for (int i = 0; i < 4; i++)
            {
                Button expand = strip.GetVisualDescendants().OfType<Button>()
                    .Single(button => ToolTip.GetTip(button) is "展开字幕列表" or "收起字幕列表");
                expand.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Flush(window);
                Assert.Equal(i % 2 == 0, window.ClientSize.Height > singleLine);
                Assert.Equal(i % 2 == 0 ? 224 : 80, window.ClientSize.Height);
                Assert.Equal(i % 2 == 0 ? 170 : 26, strip.Bounds.Height);
                if (i == 0)
                {
                    UiHost.Render(window, "mini-captions-history");
                }
            }
            strip.ToggleHistory();
            await Flush(window);
            shell.Back();
            await Flush(window);
            Assert.False(strip.Expanded);
            shell.Show(Screen.Chat, true);
            await Flush(window);
            Assert.Equal(80, window.ClientSize.Height);
            shell.Captions.Toggle();
            await Flush(window);
            Assert.Equal(collapsed, window.ClientSize.Height);
            shell.Back();
            await Flush(window);
            Assert.Equal(normal, window.ClientSize);
            Assert.Equal(SizeToContent.Manual, window.SizeToContent);
        }
        finally
        {
            window.Close();
        }
    });

    private static async Task WaitForMembers(Window window)
    {
        RankPane pane = Assert.Single(window.GetVisualDescendants().OfType<RankPane>());
        ListBox entries = Assert.Single(pane.GetVisualDescendants().OfType<ListBox>());
        TaskCompletionSource ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
        void Inspect()
        {
            if (entries.ItemCount == SampleRoom.Names.Length)
            {
                ready.TrySetResult();
            }
        }

        entries.PropertyChanged += OnChange;
        try
        {
            Inspect();
            await ready.Task.WaitAsync(TimeSpan.FromSeconds(3));
            await Flush(window);
        }
        finally
        {
            entries.PropertyChanged -= OnChange;
        }

        void OnChange(object? sender, AvaloniaPropertyChangedEventArgs e) => Inspect();
    }

    private static async Task Flush(Window window)
    {
        window.UpdateLayout();
        await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
        window.UpdateLayout();
    }

    private static void ChooseLayout(Window window, string label)
    {
        Button split = window.GetVisualDescendants().OfType<Button>().Single(b => Equals(b.Content, "分栏"));
        ContextMenu menu = split.GetVisualAncestors().OfType<Border>().Select(b => b.ContextMenu).OfType<ContextMenu>()
            .Single();
        menu.Items.OfType<MenuItem>().Single(item => Equals(item.Header, label))
            .RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
    }

    private static void Click(Window window, string label)
    {
        Button button = window.GetVisualDescendants().OfType<Button>().Single(b => Equals(b.Content, label));
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    }
}
