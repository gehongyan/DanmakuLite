using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using DanmakuLite.ViewModels;
using DanmakuLite.Views;
using DanmakuLite.Views.Messages;

namespace DanmakuLite.Tests.Views;

[Collection(nameof(WpfCollection))]
public sealed class InputHintTests(WpfTestHost host)
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task DraftHintClearsTheCaretWithoutMovingTypedText(bool mini) => host.RunAsync(() =>
    {
        ChatComposer composer = new() { DataContext = new ChatViewModel() };
        composer.SetLoggedIn(true);
        composer.SetInputOnly(mini);
        Layout(composer, mini ? 240 : 336, 56);
        AssertSpacing(composer.Input, composer.DraftHint);

        double origin = composer.Input.GetRectFromCharacterIndex(0).X;
        composer.Input.Text = "试";
        composer.UpdateLayout();
        Assert.Equal(Visibility.Collapsed, composer.DraftHint.Visibility);
        Assert.Equal(origin, composer.Input.GetRectFromCharacterIndex(0).X);
        composer.Input.Clear();
        composer.UpdateLayout();
        AssertSpacing(composer.Input, composer.DraftHint);
    });

    [Fact]
    public Task DraftHintFollowsTheEditorBeforeTheDraftIsCommitted() => host.RunAsync(() =>
    {
        ChatViewModel model = new();
        ChatComposer composer = new() { DataContext = model };
        composer.SetLoggedIn(true);
        // 模拟输入法组词时编辑器中已有文字，草稿还未收到更新。
        composer.Input.SetBinding(TextBox.TextProperty, new Binding(nameof(ChatViewModel.Draft))
        {
            Source = model,
            UpdateSourceTrigger = UpdateSourceTrigger.Explicit
        });
        Layout(composer, 336, 56);
        composer.Input.AppendText("fa");
        composer.UpdateLayout();
        Assert.Empty(model.Draft);
        Assert.Equal(Visibility.Collapsed, composer.DraftHint.Visibility);
        composer.Input.Clear();
        composer.UpdateLayout();
        AssertSpacing(composer.Input, composer.DraftHint);
    });

    [Fact]
    public Task RoomAndEmojiSearchHintsLeaveSpaceForTheCaret() => host.RunAsync(() =>
    {
        RoomsView rooms = new();
        Layout(rooms, 336, 420);
        AssertSpacing(rooms.Query, rooms.Hint);

        EmoticonPicker picker = new();
        picker.SearchBox.Visibility = Visibility.Visible;
        picker.SearchHint.Text = "搜索表情";
        Layout(picker, 336, 420);
        AssertSpacing(picker.Search, picker.SearchHint);
    });

    private static void Layout(FrameworkElement element, int width, int height)
    {
        element.Measure(new Size(width, height));
        element.Arrange(new Rect(0, 0, width, height));
        element.UpdateLayout();
    }

    private static void AssertSpacing(TextBox input, TextBlock hint)
    {
        Assert.Equal(Visibility.Visible, hint.Visibility);
        Assert.False(hint.IsHitTestVisible);
        double origin = input.GetRectFromCharacterIndex(0).X;
        double start = hint.TranslatePoint(default, input).X;
        Assert.InRange(start - origin, 2, 4);
    }
}
