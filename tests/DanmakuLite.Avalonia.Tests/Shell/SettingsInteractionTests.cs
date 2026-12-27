using Avalonia.Input;
using Avalonia.Interactivity;
using DanmakuLite.Desktop.Controls;
using DanmakuLite.Desktop.Views.Settings;
using DanmakuLite.Desktop.Views.Tools;
using DanmakuLite.Models.Layout;
using DanmakuLite.Translation;

namespace DanmakuLite.Desktop.Tests.Shell;

[Collection(nameof(UiCollection))]
public sealed class SettingsInteractionTests(UiHost ui)
{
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
            CheckBox pin = Boxes().Single(box => Equals(box.Content, "允许置顶消息"));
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
            ColorEditor editor = new(false, ThemeColors.Default);
            Task<bool> editing = editor.EditAsync(window);
            Window colors = Assert.Single(window.OwnedWindows);
            await Flush(colors);
            TextBox input = colors.GetVisualDescendants().OfType<TextBox>().First();
            input.Text = "not-hex";
            Click(colors, "应用");
            Assert.False(editing.IsCompleted);
            input.Text = "2c415d";
            UiHost.Render(colors, "color-editor");
            Click(colors, "应用");
            Assert.True(await editing);
            Assert.Equal("#2C415D", editor.Colors.Background);
            foreach (TranslationArea area in Enum.GetValues<TranslationArea>())
            {
                TranslationEditor translation = new(window.Shell, area);
                Task<TranslationProfile?> result = translation.EditAsync();
                Window dialog = Assert.Single(window.OwnedWindows);
                await Flush(dialog);
                ComboBox provider = dialog.GetVisualDescendants().OfType<ComboBox>().First();
                foreach (TranslationMode mode in Enum.GetValues<TranslationMode>())
                {
                    provider.SelectedIndex = (int)mode;
                    await Flush(dialog);
                    Assert.DoesNotContain(dialog.GetVisualDescendants().OfType<Button>(),
                        button => Equals(button.Content, "加载模型列表"));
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

    private static void Click(Window window, string label)
    {
        Button button = window.GetVisualDescendants().OfType<Button>().Single(b => Equals(b.Content, label));
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    }
}
