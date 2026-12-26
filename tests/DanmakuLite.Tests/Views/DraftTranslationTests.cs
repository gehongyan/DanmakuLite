using System.Windows;
using System.Windows.Controls;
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
        var view = new ChatView();
        view.Attach(101, new MessageTimeline());
        view.Status(live: true, loggedIn: true);
        view.Configure(new AppSettings(), width < 280, strip);
        var size = new Size(width - 2, strip ? 52 : 120);
        view.Measure(size);
        view.Arrange(new Rect(size));
        view.UpdateLayout();
        return view;
    }

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    [Theory]
    [InlineData(false, 336)]
    [InlineData(false, 240)]
    [InlineData(true, 240)]
    public Task OnlyAnExplicitActionTranslatesAndAdoptionOnlyChangesTheDraft(bool strip, int width) =>
        host.RunAsync(() =>
        {
            var view = Create(strip, width);
            Assert.Equal(Visibility.Collapsed, view.TranslateDraft.Visibility);
            var translated = new List<string>();
            var sent = new List<string>();
            view.SendRequested += _ => sent.Add(view.Draft);
            view.ConfigureDraftTranslation((text, _) =>
            {
                translated.Add(text);
                return Task.FromResult("Hello");
            }, google: true);
            Assert.False(view.TranslateDraft.IsEnabled);
            view.Input.Text = "晚上好";
            Assert.Empty(translated);
            var size = new Size(width - 2, strip ? 52 : 120);
            view.Measure(size);
            view.Arrange(new Rect(size));
            view.UpdateLayout();
            Assert.True(view.Input.ActualWidth >= 94);
            Assert.Equal(26, view.TranslateDraft.ActualWidth);
            Assert.Equal(42, view.Send.ActualWidth);
            Assert.Equal(36, view.Composer.ActualHeight);
            Click(view.TranslateDraft);
            Assert.Equal(["晚上好"], translated);
            Assert.Equal("晚上好", view.Draft);
            Assert.Equal("晚上好", view.DraftOriginal.Text);
            Assert.Equal("Hello", view.DraftResult.Text);
            Assert.Equal(Visibility.Visible, view.DraftGoogleBadge.Visibility);
            Assert.False(view.Send.IsEnabled);
            Click(view.Send);
            using var hwnd = new HwndSource(new HwndSourceParameters("DraftPreview") { WindowStyle = 0 });
            var enter = new KeyEventArgs(Keyboard.PrimaryDevice, hwnd, 0, Key.Enter) { RoutedEvent = Keyboard.KeyDownEvent };
            view.Input.RaiseEvent(enter);
            Assert.True(enter.Handled);
            Assert.Empty(sent);
            Click(view.AdoptTranslation);
            Assert.Empty(sent);
            Assert.Equal(Visibility.Collapsed, view.DraftPreview.Visibility);
            Assert.Equal("Hello", view.Draft);
            Assert.True(view.Send.IsEnabled);
            Click(view.Send);
            Assert.Equal(["Hello"], sent);
        });

    [Fact]
    public Task DisabledGuestAndEmptyDraftNeverCallTheTranslator() => host.RunAsync(() =>
    {
        var view = Create();
        int calls = 0;
        view.ConfigureDraftTranslation((_, _) =>
        {
            calls++;
            return Task.FromResult("Hello");
        }, google: false);
        view.Input.Text = "  ";
        Click(view.TranslateDraft);
        view.Input.Text = "晚上好";
        view.Status(true, false);
        Assert.Equal(Visibility.Collapsed, view.TranslateDraft.Visibility);
        Click(view.TranslateDraft);
        view.Status(true, true);
        view.BeginSend();
        view.Input.Text = "新的草稿";
        Assert.False(view.TranslateDraft.IsEnabled);
        Click(view.TranslateDraft);
        view.EndSend(success: false);
        Assert.True(view.TranslateDraft.IsEnabled);
        view.ConfigureDraftTranslation(null, false);
        Assert.Equal(Visibility.Collapsed, view.TranslateDraft.Visibility);
        Click(view.TranslateDraft);
        Assert.Equal(0, calls);
    });

    [Fact]
    public Task SignedInViewerCanTranslateAndSendBeforeTheStreamStarts() => host.RunAsync(() =>
    {
        var view = Create();
        var sent = new List<string>();
        view.SendRequested += _ => sent.Add(view.Draft);
        view.ConfigureDraftTranslation((_, _) => Task.FromResult("Hello"), google: false);
        view.Status(live: false, loggedIn: true);
        view.Input.Text = "晚上好";
        Click(view.TranslateDraft);
        view.Status(live: false, loggedIn: true);
        Click(view.AdoptTranslation);
        Click(view.Send);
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
        var answer = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var pending = Task.CompletedTask;
        ChatView view = null!;
        await host.RunAsync(() =>
        {
            view = Create();
            var token = CancellationToken.None;
            view.ConfigureDraftTranslation((_, ct) => { token = ct; return answer.Task; }, google: true);
            view.Input.Text = "第一条";
            pending = view.PreviewDraftAsync();
            Assert.False(view.AdoptTranslation.IsEnabled);
            switch (action)
            {
                case "edit": view.Input.Text = "修改"; break;
                case "room": view.Attach(102, new MessageTimeline()); break;
                case "config": view.ConfigureDraftTranslation(null, false); break;
                case "logout": view.Status(true, false); break;
                case "sending": view.BeginSend(); break;
                case "cancel": Click(view.CancelTranslation); break;
                case "escape": Assert.True(view.CloseComposer()); break;
                case "exit": view.ClosePicker(); break;
                case "unload": view.RaiseEvent(new RoutedEventArgs(FrameworkElement.UnloadedEvent)); break;
            }
            Assert.True(token.IsCancellationRequested);
            Assert.Equal(Visibility.Collapsed, view.DraftPreview.Visibility);
            Assert.Empty(view.DraftOriginal.Text);
            view.Status(true, true);
            if (view.Sending) view.EndSend(success: false);
            view.ConfigureDraftTranslation((_, _) => Task.FromResult("新的译文"), google: false);
            view.Input.Text = "第二条";
            Click(view.TranslateDraft);
            Assert.Equal("新的译文", view.DraftResult.Text);
        });
        answer.SetResult("已过期的译文");
        await pending.WaitAsync(TimeSpan.FromSeconds(5));
        await host.RunAsync(() =>
        {
            Assert.Equal("第二条", view.Draft);
            Assert.Equal("新的译文", view.DraftResult.Text);
            Assert.Equal(Visibility.Collapsed, view.DraftGoogleBadge.Visibility);
            Click(view.CancelTranslation);
            Assert.Equal("第二条", view.Draft);
        });
    }

    [Fact]
    public Task FailedTranslationPreservesTheDraftAndCannotBeAdopted() => host.RunAsync(() =>
    {
        var view = Create();
        view.Input.Text = "原文";
        view.ConfigureDraftTranslation((_, _) => Task.FromException<string>(new Exception("raw response")), google: true);
        Click(view.TranslateDraft);
        Assert.False(view.AdoptTranslation.IsEnabled);
        Assert.Equal(Visibility.Collapsed, view.DraftGoogleBadge.Visibility);
        Assert.DoesNotContain("raw response", view.DraftResult.Text);
        Click(view.AdoptTranslation);
        Click(view.CancelTranslation);
        Assert.Equal("原文", view.Draft);
        Assert.True(view.Send.IsEnabled);
    });
}
