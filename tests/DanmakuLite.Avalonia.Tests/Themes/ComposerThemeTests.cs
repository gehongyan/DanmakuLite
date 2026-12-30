using Avalonia.Controls.Presenters;
using Avalonia.Input;
using DanmakuLite.Desktop.Shell;
using DanmakuLite.Desktop.Views.Composer;
using static DanmakuLite.Desktop.Tests.Themes.ThemeHost;

namespace DanmakuLite.Desktop.Tests.Themes;

[Collection(nameof(UiCollection))]
public sealed class ComposerThemeTests(UiHost ui)
{
    [Theory]
    [InlineData(false, 1.0)]
    [InlineData(true, 1.0)]
    [InlineData(false, 1.25)]
    [InlineData(true, 1.5)]
    [InlineData(true, 2.0)]
    public Task PlaceholderClearsTheCaretAndHidesWhileComposing(bool mini, double scale) => ui.Run(() =>
    {
        using ClientContext context = new(true, 1024, 800);
        ChatComposer editor = Create(context);
        editor.Configure(compact: false, mini);
        using ThemeHost host = new(editor, mini ? 240 : 338, 64);
        host.Window.SetRenderScaling(scale);
        editor.Compose();
        host.Window.UpdateLayout();
        TextBox input = editor.Input;
        TextPresenter presenter = Part<TextPresenter>(input, "PART_TextPresenter");
        TextBlock hint = Part<TextBlock>(input, "Placeholder");
        double origin = presenter.TranslatePoint(default, input)!.Value.X;
        double margin = hint.TranslatePoint(default, input)!.Value.X - origin;
        Assert.InRange(margin, 2, 4);
        Assert.True(hint.IsEffectivelyVisible);
        Assert.False(hint.IsHitTestVisible);

        presenter.PreeditText = "ce";
        host.Window.UpdateLayout();
        Assert.False(hint.IsVisible);
        Assert.True(string.IsNullOrEmpty(input.Text));
        presenter.PreeditText = "";
        host.Window.UpdateLayout();
        Assert.True(hint.IsVisible);

        host.Window.KeyTextInput("测");
        host.Window.UpdateLayout();
        Assert.Equal("测", input.Text);
        Assert.False(hint.IsVisible);
        Assert.Equal(origin, presenter.TranslatePoint(default, input)!.Value.X);
        input.Clear();
        host.Window.UpdateLayout();
        Assert.True(hint.IsVisible);
        Assert.Same(presenter, Part<TextPresenter>(input, "PART_TextPresenter"));
    });

    [Fact]
    public Task CountsFollowTheFieldOrTheSendButtonWithoutChangingTheDraft() => ui.Run(() =>
    {
        using ClientContext context = new(true, 1024, 800);
        StackPanel editors = new();
        foreach (int width in new[] { 338, 254 })
        {
            foreach (string text in new[] { "", "你好AB😀", "你好AB😀!!", "你好AB😀!!!" })
            {
                ChatComposer editor = Create(context);
                editor.Width = width;
                editor.Margin = new Thickness(5);
                editor.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center;
                editor.SetLengthLimit(12);
                editor.Input.Text = text;
                editors.Children.Add(editor);
            }
        }
        using ThemeHost host = new(editors, 350, 368);
        host.Window.UpdateLayout();
        foreach (ChatComposer editor in editors.Children.Cast<ChatComposer>())
        {
            Assert.Equal(36, editor.Bounds.Height);
            Button send = FindSend(editor);
            Assert.Equal(42, send.Bounds.Width);
            string draft = editor.Input.Text!;
            int units = draft.Length == 0 ? 0 : draft.Length + 4;
            var labels = editor.GetVisualDescendants().OfType<TextBlock>()
                .Where(t => t.IsEffectivelyVisible && t.Text == $"{units}/12").ToArray();
            Assert.Equal(units == 0 ? 0 : 1, labels.Length);
            if (units > 0)
            {
                Assert.Equal(editor.Width < 268, labels[0].GetVisualAncestors().Contains(send));
            }
            Assert.Equal(units <= 12, send.IsEnabled);
            var colors = Palette.Current;
            var expected = units > 12 ? colors.PendingPanel : units == 12 ? colors.Gold : colors.Mint;
            Assert.Equal(expected.Color, ColorOf(send.Background));
            Assert.Equal(1, Part<Border>(send, "Body").Opacity);
        }
        UiHost.Render(host.Window, "composer");
        Palette.Apply(Application.Current!, new AppSettings(), true);
        UiHost.Render(host.Window, "composer-light");
    });

    [Fact]
    public Task LimitsAreRequestedOnlyWhenEditingAndExpiredLimitsNeverBlockTheNextRoom() => ui.Run(() =>
    {
        using ClientContext context = new(true, 1024, 800);
        ChatComposer editor = Create(context);
        using ThemeHost host = new(editor, 338, 64);
        List<string> sent = [];
        int requested = 0;
        editor.LimitRequested += () => requested++;
        editor.Send += _ => sent.Add(editor.Input.Text!);
        void Enter()
        {
            host.Window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            host.Window.KeyReleaseQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        }

        editor.Compose();
        editor.Input.Text = "中";
        int starting = requested;
        Assert.True(starting >= 1);
        editor.Input.Text = "  中A😀  ";
        Assert.Equal(starting, requested);
        Button send = FindSend(editor);
        Assert.Contains("上限暂未获取", Assert.IsType<string>(ToolTip.GetTip(send)));
        editor.SetLengthLimit(6);
        Enter();
        Assert.Empty(sent);
        Assert.Equal("  中A😀  ", editor.Input.Text);
        Assert.Contains("超出 1 单位", Assert.IsType<string>(ToolTip.GetTip(send)));
        editor.SetLengthLimit(7);
        Enter();
        Assert.Equal(["  中A😀  "], sent);
        editor.Attach(SampleRoom.First + 1, SampleRoom.First + 1);
        editor.Input.Text = "新的草稿不会被旧房间上限限制";
        Assert.Contains("上限暂未获取", Assert.IsType<string>(ToolTip.GetTip(send)));
        Assert.True(send.IsEnabled);
    });

    [Fact]
    public Task ClosingAPreviewCancelsStaleTranslationsAndAdoptionPreservesTheOriginal() => ui.RunAsync(async () =>
    {
        Border anchor = new();
        using ThemeHost host = new(anchor, 380, 150);
        DraftPreview preview = new();
        TaskCompletionSource<string> late = new(TaskCreationOptions.RunContinuationsAsynchronously);
        bool canceled = false;
        Task old = preview.ShowAsync(anchor, "第一条", (_, token) =>
        {
            token.Register(() => canceled = true);
            return late.Task;
        }, false);
        Assert.True(preview.IsOpen);
        preview.Close();
        Assert.True(canceled);
        await preview.ShowAsync(anchor, "第二条", (_, _) => Task.FromResult("译文\n测试"), false);
        late.SetResult("超时译文");
        await old;
        await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
        Assert.True(preview.IsOpen);
        Assert.Equal(282, preview.FindAncestorOfType<FlyoutPresenter>()!.Bounds.Width);
        (string Draft, string Result)? adopted = null;
        preview.Adopted += (original, result) => adopted = (original, result);
        Button adopt = Assert.Single(preview.GetVisualDescendants().OfType<Button>(),
            item => item.Content as string == "采用译文");
        Assert.True(adopt.IsEnabled);
        adopt.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Assert.False(preview.IsOpen);
        Assert.Equal(("第二条", "译文 测试"), adopted);
    });

    [Fact]
    public Task PendingFailureCannotOverwriteAnImeComposition() => ui.Run(() =>
    {
        using ClientContext context = new(true, 1024, 800);
        ChatComposer editor = Create(context);
        using ThemeHost host = new(editor, 338, 64);
        editor.Compose();
        editor.Input.Text = "原草稿";
        editor.BeginSend(false);
        TextPresenter presenter = Part<TextPresenter>(editor.Input, "PART_TextPresenter");
        presenter.PreeditText = "xin";
        editor.EndSend(false);
        Assert.True(string.IsNullOrEmpty(editor.Input.Text));
        Assert.Equal("xin", presenter.PreeditText);
        Assert.True(editor.Input.IsFocused);
    });

    private static ChatComposer Create(ClientContext context)
    {
        ChatComposer editor = new(context, new ChatViewModel());
        editor.Attach(SampleRoom.First, SampleRoom.First);
        editor.SetLoggedIn(true);
        editor.SetTranslation((s, _) => Task.FromResult(s), false);
        return editor;
    }

    private static Button FindSend(ChatComposer editor) => Assert.Single(editor.GetVisualDescendants()
        .OfType<Button>(), item => item.Classes.Contains("primary"));
}
