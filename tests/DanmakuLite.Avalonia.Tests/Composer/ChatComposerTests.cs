using Avalonia.Controls.Presenters;
using Avalonia.Input;
using DanmakuLite.Desktop.Shell;
using DanmakuLite.Desktop.Views.Composer;

namespace DanmakuLite.Desktop.Tests.Composer;

[Collection(nameof(UiCollection))]
public sealed class ChatComposerTests(UiHost ui)
{
    [Fact]
    public Task VerticalArrowsFollowHomeAndEndWithoutInterferingWithComposition() => ui.Run(() =>
    {
        using ClientContext context = new(true, 1024, 800);
        ChatViewModel model = new();
        ChatComposer composer = new(context, model);
        composer.SetLoggedIn(true);
        composer.Attach(SampleRoom.First, SampleRoom.First);
        Window window = new() { Width = 334, Height = 90, Content = composer };
        try
        {
            window.Show();
            composer.Compose();
            window.UpdateLayout();
            const string draft = "你好😀今晚好";
            window.KeyTextInput(draft);
            TextBox input = composer.Input;
            input.CaretIndex = 2;
            TextPresenter presenter = input.GetVisualDescendants().OfType<TextPresenter>().First();
            presenter.PreeditText = "an";
            Press(PhysicalKey.ArrowDown);
            Press(PhysicalKey.ArrowUp);
            Assert.Equal(2, input.CaretIndex);
            presenter.PreeditText = "";
            Press(PhysicalKey.ArrowDown);
            Assert.Equal(draft.Length, input.CaretIndex);
            Press(PhysicalKey.ArrowUp);
            Assert.Equal(0, input.CaretIndex);
            input.CaretIndex = 2;
            Press(PhysicalKey.ArrowUp, RawInputModifiers.Shift);
            Assert.Equal("你好", input.SelectedText);
            Press(PhysicalKey.ArrowDown, RawInputModifiers.Shift);
            Assert.Equal("😀今晚好", input.SelectedText);
            Assert.Equal(draft, model.Draft);
            Assert.True(input.IsFocused);
        }
        finally
        {
            window.Close();
        }

        void Press(PhysicalKey key, RawInputModifiers modifiers = RawInputModifiers.None)
        {
            window.KeyPressQwerty(key, modifiers);
            window.KeyReleaseQwerty(key, modifiers);
        }
    });

    [Fact]
    public Task EnterPreservesEditorFocusAndDoesNotSendDuringComposition() => ui.Run(() =>
    {
        using ClientContext context = new(true, 1024, 800);
        ChatViewModel model = new();
        ChatComposer composer = new(context, model);
        Window window = new() { Width = 334, Height = 90, Content = composer };
        List<string> drafts = [];
        composer.Send += _ =>
        {
            drafts.Add(model.Draft);
            composer.BeginSend(false);
            composer.EndSend(true);
        };

        void Enter()
        {
            window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            window.KeyReleaseQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        }

        try
        {
            composer.SetLoggedIn(true);
            composer.Attach(SampleRoom.First, SampleRoom.First);
            window.Show();
            composer.Compose();
            window.UpdateLayout();
            window.KeyTextInput("你好");
            Assert.Equal("你好", model.Draft);
            TextPresenter presenter = composer.Input.GetVisualDescendants().OfType<TextPresenter>().First();
            presenter.PreeditText = "shi";
            Enter();
            Assert.Empty(drafts);
            presenter.PreeditText = "";
            Enter();
            window.KeyTextInput("下条");
            Enter();
            Assert.Equal(["你好", "下条"], drafts);
            Assert.True(composer.Input.IsFocused);
            Assert.Empty(model.Draft);
            Assert.Same(presenter, composer.Input.GetVisualDescendants().OfType<TextPresenter>().First());
        }
        finally
        {
            window.Close();
        }
    });

    [Fact]
    public Task FailedSendRestoresTheOriginalUnlessTypingContinued() => ui.Run(() =>
    {
        using ClientContext context = new(true, 1024, 800);
        ChatViewModel model = new();
        ChatComposer composer = new(context, model);
        composer.Attach(SampleRoom.First, SampleRoom.First);
        composer.Input.Text = "原草稿";
        composer.BeginSend(false);
        composer.EndSend(false);
        Assert.Equal("原草稿", model.Draft);
        composer.BeginSend(false);
        composer.Input.Text = "已经开始写下一条";
        composer.EndSend(false);
        Assert.Equal("已经开始写下一条", model.Draft);
        composer.Attach(SampleRoom.First + 1, SampleRoom.First + 1);
        Assert.Empty(model.Draft);
        composer.Attach(SampleRoom.First, SampleRoom.First);
        Assert.Equal("已经开始写下一条", model.Draft);
    });
}
