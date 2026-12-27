using Avalonia.Controls.Presenters;
using Avalonia.Input;
using DanmakuLite.Desktop.Shell;
using DanmakuLite.Desktop.Views.Composer;

namespace DanmakuLite.Desktop.Tests.Composer;

[Collection(nameof(UiCollection))]
public sealed class ChatComposerTests(UiHost ui)
{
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
