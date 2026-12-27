using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using DanmakuLite.Bilibili.Messages;
using DanmakuLite.Models;
using DanmakuLite.Views;

namespace DanmakuLite.Tests.Views;

[Collection(nameof(WpfCollection))]
public sealed class DraftTranslationTests(WpfTestHost host)
{
    private static ChatView Create(bool strip = false, int width = 336)
    {
        ChatView view = new();
        view.Attach(101, new MessageTimeline());
        view.Status(live: true, loggedIn: true);
        view.Configure(new AppSettings(), width < 280, strip);
        Size size = new(width - 2, strip ? 52 : 120);
        view.Measure(size);
        view.Arrange(new Rect(size));
        view.UpdateLayout();
        return view;
    }

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

    [Theory]
    [InlineData(false, 336)]
    [InlineData(false, 240)]
    [InlineData(true, 240)]
    public Task OnlyAnExplicitActionTranslatesAndAdoptionOnlyChangesTheDraft(bool strip, int width) =>
        host.RunAsync(() =>
        {
            ChatView view = Create(strip, width);
            Assert.Equal(Visibility.Collapsed, view.Composer.TranslateDraft.Visibility);
            List<string> translated = new();
            List<string> sent = new();
            view.SendRequested += _ => sent.Add(view.Draft);
            view.Composer.ConfigureDraftTranslation((text, _) =>
            {
                translated.Add(text);
                return Task.FromResult("Hello");
            }, google: true);
            Assert.False(view.Composer.TranslateDraft.IsEnabled);
            view.Composer.Input.Text = "晚上好";
            Assert.Empty(translated);
            Size size = new(width - 2, strip ? 52 : 120);
            view.Measure(size);
            view.Arrange(new Rect(size));
            view.UpdateLayout();
            Assert.True(view.Composer.Input.ActualWidth >= 94);
            Assert.Equal(26, view.Composer.TranslateDraft.ActualWidth);
            Assert.Equal(42, view.Composer.Send.ActualWidth);
            Assert.Equal(36, view.Composer.ActualHeight);
            Click(view.Composer.TranslateDraft);
            Assert.Equal(["晚上好"], translated);
            Assert.Equal("晚上好", view.Draft);
            Assert.Equal("晚上好", view.Composer.DraftOriginal.Text);
            Assert.Equal("Hello", view.Composer.DraftResult.Text);
            Assert.Equal(Visibility.Visible, view.Composer.DraftGoogleBadge.Visibility);
            Assert.False(view.Composer.Send.IsEnabled);
            Click(view.Composer.Send);
            using HwndSource hwnd = new(new HwndSourceParameters("DraftPreview") { WindowStyle = 0 });
            KeyEventArgs enter = new(Keyboard.PrimaryDevice, hwnd, 0, Key.Enter)
            {
                RoutedEvent = Keyboard.KeyDownEvent
            };
            view.Composer.Input.RaiseEvent(enter);
            Assert.True(enter.Handled);
            Assert.Empty(sent);
            Click(view.Composer.AdoptTranslation);
            Assert.Empty(sent);
            Assert.Equal(Visibility.Collapsed, view.Composer.DraftPreview.Visibility);
            Assert.Equal("Hello", view.Draft);
            Assert.True(view.Composer.Send.IsEnabled);
            Click(view.Composer.Send);
            Assert.Equal(["Hello"], sent);
        });

    [Fact]
    public Task DisabledGuestAndEmptyDraftNeverCallTheTranslator() => host.RunAsync(() =>
    {
        ChatView view = Create();
        int calls = 0;
        view.Composer.ConfigureDraftTranslation((_, _) =>
        {
            calls++;
            return Task.FromResult("Hello");
        }, google: false);
        view.Composer.Input.Text = "  ";
        Click(view.Composer.TranslateDraft);
        view.Composer.Input.Text = "晚上好";
        view.Status(true, false);
        Assert.Equal(Visibility.Collapsed, view.Composer.TranslateDraft.Visibility);
        Click(view.Composer.TranslateDraft);
        view.Status(true, true);
        view.BeginSend();
        view.Composer.Input.Text = "新的草稿";
        Assert.False(view.Composer.TranslateDraft.IsEnabled);
        Click(view.Composer.TranslateDraft);
        view.EndSend(success: false);
        Assert.True(view.Composer.TranslateDraft.IsEnabled);
        view.Composer.ConfigureDraftTranslation(null, false);
        Assert.Equal(Visibility.Collapsed, view.Composer.TranslateDraft.Visibility);
        Click(view.Composer.TranslateDraft);
        Assert.Equal(0, calls);
    });

    [Fact]
    public Task SignedInViewerCanTranslateAndSendBeforeTheStreamStarts() => host.RunAsync(() =>
    {
        ChatView view = Create();
        List<string> sent = new();
        view.SendRequested += _ => sent.Add(view.Draft);
        view.Composer.ConfigureDraftTranslation((_, _) => Task.FromResult("Hello"), google: false);
        view.Status(live: false, loggedIn: true);
        view.Composer.Input.Text = "晚上好";
        Click(view.Composer.TranslateDraft);
        view.Status(live: false, loggedIn: true);
        Click(view.Composer.AdoptTranslation);
        Click(view.Composer.Send);
        Assert.Equal(["Hello"], sent);
    });

    [Theory]
    [InlineData("edit")]
    [InlineData("room")]
    [InlineData("config")]
    [InlineData("logout")]
    [InlineData("sending")]
    [InlineData("cancel")]
    [InlineData("escape")]
    [InlineData("exit")]
    [InlineData("unload")]
    public async Task CancelledRequestsCannotReplaceANewerPreview(string action)
    {
        TaskCompletionSource<string> answer = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Task pending = Task.CompletedTask;
        ChatView view = await host.CreateAsync(static () => Create());
        await host.RunAsync(() =>
        {
            CancellationToken token = CancellationToken.None;
            view.Composer.ConfigureDraftTranslation((_, ct) =>
            {
                token = ct;
                return answer.Task;
            }, google: true);
            view.Composer.Input.Text = "第一条";
            pending = view.Composer.PreviewDraftAsync();
            Assert.False(view.Composer.AdoptTranslation.IsEnabled);
            switch (action)
            {
                case "edit":
                    view.Composer.Input.Text = "修改";
                    break;
                case "room":
                    view.Attach(102, new MessageTimeline());
                    break;
                case "config":
                    view.Composer.ConfigureDraftTranslation(null, false);
                    break;
                case "logout":
                    view.Status(true, false);
                    break;
                case "sending":
                    view.BeginSend();
                    break;
                case "cancel":
                    Click(view.Composer.CancelTranslation);
                    break;
                case "escape":
                    Assert.True(view.CloseComposer());
                    break;
                case "exit":
                    view.Composer.ClosePicker();
                    break;
                case "unload":
                    view.RaiseEvent(new RoutedEventArgs(FrameworkElement.UnloadedEvent));
                    break;
            }
            Assert.True(token.IsCancellationRequested);
            Assert.Equal(Visibility.Collapsed, view.Composer.DraftPreview.Visibility);
            Assert.Empty(view.Composer.DraftOriginal.Text);
            view.Status(true, true);
            if (view.Sending)
            {
                view.EndSend(success: false);
            }

            view.Composer.ConfigureDraftTranslation((_, _) => Task.FromResult("新的译文"), google: false);
            view.Composer.Input.Text = "第二条";
            Click(view.Composer.TranslateDraft);
            Assert.Equal("新的译文", view.Composer.DraftResult.Text);
        });
        answer.SetResult("已过期的译文");
        await pending.WaitAsync(TimeSpan.FromSeconds(5));
        await host.RunAsync(() =>
        {
            Assert.Equal("第二条", view.Draft);
            Assert.Equal("新的译文", view.Composer.DraftResult.Text);
            Assert.Equal(Visibility.Collapsed, view.Composer.DraftGoogleBadge.Visibility);
            Click(view.Composer.CancelTranslation);
            Assert.Equal("第二条", view.Draft);
        });
    }

    [Fact]
    public Task FailedTranslationPreservesTheDraftAndCannotBeAdopted() => host.RunAsync(() =>
    {
        ChatView view = Create();
        view.Composer.Input.Text = "原文";
        view.Composer.ConfigureDraftTranslation((_, _) =>
            Task.FromException<string>(new Exception("raw response")), google: true);
        Click(view.Composer.TranslateDraft);
        Assert.False(view.Composer.AdoptTranslation.IsEnabled);
        Assert.Equal(Visibility.Collapsed, view.Composer.DraftGoogleBadge.Visibility);
        Assert.DoesNotContain("raw response", view.Composer.DraftResult.Text);
        Click(view.Composer.AdoptTranslation);
        Click(view.Composer.CancelTranslation);
        Assert.Equal("原文", view.Draft);
        Assert.True(view.Composer.Send.IsEnabled);
    });
}
