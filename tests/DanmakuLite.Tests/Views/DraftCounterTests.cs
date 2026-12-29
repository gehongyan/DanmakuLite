using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using DanmakuLite.Bilibili.Messages;
using DanmakuLite.Models;
using DanmakuLite.Views;
using DanmakuLite.Views.Messages;

namespace DanmakuLite.Tests.Views;

[Collection(nameof(WpfCollection))]
public sealed class DraftCounterTests(WpfTestHost host)
{
    private static ChatView Create()
    {
        ChatView view = new();
        view.Attach(101, new MessageTimeline());
        view.Status(live: true, loggedIn: true);
        Layout(view, 336);
        return view;
    }

    private static void Layout(ChatView view, int width, bool strip = false)
    {
        view.Configure(new AppSettings(), width < 280, strip);
        Size size = new(width - 2, strip ? 52 : 120);
        view.Measure(size);
        view.Arrange(new Rect(size));
        view.UpdateLayout();
    }

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

    [Fact]
    public Task SenderMapsVerticalArrowsToLineBoundariesAndPreservesTheDraft() => host.RunAsync(() =>
    {
        ChatView view = Create();
        TextBox input = view.Composer.Input;
        using HwndSource source = new(new HwndSourceParameters("Draft keys") { WindowStyle = 0 });
        source.RootVisual = view;
        const string draft = "你好😀今晚好";
        input.Text = draft;
        Layout(view, 336);
        input.CaretIndex = 2;
        Assert.False(Press(Key.ImeProcessed));
        Assert.Equal(2, input.CaretIndex);
        Assert.True(Press(Key.Down));
        Assert.Equal(draft.Length, input.CaretIndex);
        Assert.True(Press(Key.Up));
        Assert.Equal(0, input.CaretIndex);
        input.CaretIndex = 2;
        Extend(Key.Up);
        Assert.Equal("你好", input.SelectedText);
        Extend(Key.Down);
        Assert.Equal("😀今晚好", input.SelectedText);
        Assert.Equal(draft, input.Text);

        void Extend(Key key)
        {
            KeyBinding binding = Assert.Single(input.InputBindings.OfType<KeyBinding>(),
                item => item.Key == key && item.Modifiers == ModifierKeys.Shift);
            Assert.IsAssignableFrom<RoutedCommand>(binding.Command).Execute(null, input);
        }

        bool Press(Key key)
        {
            KeyEventArgs args = new(Keyboard.PrimaryDevice, source, 0, key) { RoutedEvent = Keyboard.KeyDownEvent };
            input.RaiseEvent(args);
            return args.Handled;
        }
    });

    [Fact]
    public Task CounterDoesNotEditTheDraftAndOnlyRequestsAtTheStartOfInput() => host.RunAsync(() =>
    {
        ChatView view = Create();
        ChatComposer editor = view.Composer;
        int requests = 0;
        editor.LimitRequested += () => requests++;
        Assert.Equal(Visibility.Collapsed, editor.LengthLabel.Visibility);
        editor.Input.Text = "   ";
        Assert.Equal(Visibility.Collapsed, editor.LengthLabel.Visibility);
        Assert.Equal(0, requests);
        editor.Input.Text = "A";
        editor.Input.Text = "A中";
        editor.Input.Text = " A中😀 ";
        editor.Input.Select(1, 2);
        Assert.Equal(Visibility.Visible, editor.LengthLabel.Visibility);
        Assert.Equal("7/—", editor.LengthLabel.Text);
        Assert.True(editor.Send.IsEnabled);
        editor.SetLengthLimit(80);
        Assert.Equal("7/80", editor.LengthLabel.Text);
        Assert.Equal("A中", editor.Input.SelectedText);
        Assert.Equal(" A中😀 ", view.Draft);
        Assert.Equal(1, requests);
        view.Status(live: false, loggedIn: true);
        Assert.Equal(1, requests);
        view.Status(live: false, loggedIn: false);
        Assert.Equal(Visibility.Collapsed, editor.LengthLabel.Visibility);
        Assert.Equal(Visibility.Collapsed, editor.CompactLength.Visibility);
        Assert.Empty(AutomationProperties.GetHelpText(editor.Input));
    });

    [Fact]
    public Task OverLimitBlocksBothSendActionsAndPreservesCompositionAndTheWholeDraft() => host.RunAsync(() =>
    {
        ChatView view = Create();
        ChatComposer editor = view.Composer;
        List<string> sent = [];
        view.SendRequested += _ => sent.Add(view.Draft);
        using HwndSource hwnd = new(new HwndSourceParameters("DraftLength") { WindowStyle = 0 });
        KeyEventArgs Press(Key key)
        {
            KeyEventArgs args = new(Keyboard.PrimaryDevice, hwnd, 0, key) { RoutedEvent = Keyboard.KeyDownEvent };
            editor.Input.RaiseEvent(args);
            return args;
        }

        editor.SetLengthLimit(7);
        editor.Input.Text = "A中😀好";
        Assert.False(editor.Send.IsEnabled);
        Assert.True(editor.EmojiButton.IsEnabled);
        Assert.Equal(Visibility.Visible, editor.OverLimit.Visibility);
        Assert.Equal("9/7", editor.LengthLabel.Text);
        Assert.Contains("超出 2", AutomationProperties.GetHelpText(editor.Input));
        Assert.Same(editor.FindResource("Gold"), editor.DraftField.BorderBrush);
        Assert.Same(editor.FindResource("Gold"), editor.OverLimit.Foreground);
        Assert.False(Press(Key.ImeProcessed).Handled);
        Assert.True(Press(Key.Enter).Handled);
        Click(editor.Send);
        Assert.Empty(sent);
        Assert.Equal("A中😀好", view.Draft);
        editor.Input.Text = "A中😀";
        Assert.True(editor.Send.IsEnabled);
        Assert.Equal(Visibility.Collapsed, editor.OverLimit.Visibility);
        Assert.Same(editor.FindResource("OnGold"), editor.SendIcon.Fill);
        Assert.True(Press(Key.Enter).Handled);
        Assert.Equal(["A中😀"], sent);
        editor.Input.Text = "A中";
        Assert.Same(editor.FindResource("Line"), editor.DraftField.BorderBrush);
        Assert.Same(editor.FindResource("Mint"), editor.Send.Background);
        Assert.Same(editor.FindResource("OnMint"), editor.SendIcon.Fill);
    });

    [Fact]
    public Task TranslationAndRestoredDraftUseTheCurrentRoomLimit() => host.RunTaskAsync(async () =>
    {
        ChatView view = Create();
        ChatComposer editor = view.Composer;
        editor.SetLengthLimit(4);
        editor.ConfigureDraftTranslation((_, _) => Task.FromResult("晚上好"), google: false);
        editor.Input.Text = "Hi";
        await editor.PreviewDraftAsync();
        Click(editor.AdoptTranslation);
        Assert.Equal("晚上好", view.Draft);
        Assert.Equal("6/4", editor.LengthLabel.Text);
        Assert.False(editor.Send.IsEnabled);
        Assert.True(editor.TranslateDraft.IsEnabled);
        view.Attach(102, new MessageTimeline());
        Assert.Equal(Visibility.Collapsed, editor.LengthLabel.Visibility);
        editor.SetLengthLimit(5);
        view.Attach(101, new MessageTimeline());
        Assert.Equal("6/—", editor.LengthLabel.Text);
        editor.SetLengthLimit(8);
        Assert.True(editor.Send.IsEnabled);
        view.BeginSend();
        Assert.Equal(Visibility.Collapsed, editor.LengthLabel.Visibility);
        view.EndSend(success: false);
        Assert.Equal("6/8", editor.LengthLabel.Text);
        Assert.Equal("晚上好", view.Draft);
        view.BeginSend();
        view.EndSend(success: true);
        Assert.Equal(Visibility.Collapsed, editor.LengthLabel.Visibility);
    });

    [Theory]
    [InlineData(240, false)]
    [InlineData(240, true)]
    [InlineData(336, false)]
    public Task CounterFollowsResizingWithoutCrowdingTheInput(int width, bool strip) => host.RunAsync(() =>
    {
        ChatView view = Create();
        ChatComposer editor = view.Composer;
        editor.ConfigureDraftTranslation((text, _) => Task.FromResult(text), google: false);
        editor.SetLengthLimit(120);
        editor.Input.Text = new string('中', 50);
        foreach (int current in new[] { width, 440, width })
        {
            Layout(view, current, strip);
            TextBlock active = current == 240 ? editor.CompactLength : editor.LengthLabel;
            TextBlock hidden = current == 240 ? editor.LengthLabel : editor.CompactLength;
            Assert.Equal(Visibility.Visible, active.Visibility);
            Assert.Equal(Visibility.Collapsed, hidden.Visibility);
            Assert.Equal("100/120", active.Text);
            Assert.True(editor.Input.ActualWidth >= 94);
            Assert.Equal(42, editor.Send.ActualWidth);
            Assert.Equal(35, editor.Send.ActualHeight);
            Assert.Equal(36, editor.ActualHeight);
            double textWidth = active.DesiredSize.Width - active.Margin.Left - active.Margin.Right;
            Assert.True(active.ActualWidth + 0.1 >= textWidth);
            if (active == editor.CompactLength)
            {
                Point start = active.TranslatePoint(new Point(0, 0), editor.Send);
                Point end = active.TranslatePoint(new Point(active.ActualWidth, active.ActualHeight), editor.Send);
                Assert.InRange(start.X, 1, editor.Send.ActualWidth);
                Assert.InRange(end.X, start.X + 1, editor.Send.ActualWidth - 1);
                Assert.InRange(end.Y, start.Y + 1, editor.Send.ActualHeight);
            }
            Assert.InRange(editor.SendGlyph.ActualHeight, 1, 20);
        }
    });
}
