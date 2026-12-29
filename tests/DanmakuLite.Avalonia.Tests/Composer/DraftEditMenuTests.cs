using Avalonia.Input;
using Avalonia.Layout;
using DanmakuLite.Desktop.Shell;
using DanmakuLite.Desktop.Tests.Themes;
using DanmakuLite.Desktop.Views.Composer;

namespace DanmakuLite.Desktop.Tests.Composer;

[Collection(nameof(UiCollection))]
public sealed class DraftEditMenuTests(UiHost ui)
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task RightClickKeepsTheSelectionAndEditsTheSameDraft(bool mini) => ui.RunAsync(async () =>
    {
        using ClientContext context = new(true, 1024, 800, play: false);
        ChatViewModel model = new();
        ChatComposer composer = new(context, model) { VerticalAlignment = VerticalAlignment.Bottom };
        composer.SetLoggedIn(true);
        composer.Attach(SampleRoom.First, SampleRoom.First);
        composer.Configure(false, mini);
        using ThemeHost host = new(composer, 380, 388, light: mini);
        int sent = 0;
        composer.Send += _ => sent++;
        TextBox input = composer.Input;
        ContextMenu menu = Assert.IsType<ContextMenu>(input.ContextMenu);
        composer.Compose();
        const string text = "今晚听歌😀";
        host.Window.KeyTextInput(text);
        input.SelectAll();
        await Open();
        UiHost.Render(host.Window, $"draft-menu-{mini}");
        Assert.Equal(text, input.SelectedText);
        Assert.Equal("Ctrl+C", Item("复制").InputGesture?.ToString());
        await Choose("复制");
        Assert.Equal(text, model.Draft);
        await Open();
        await Choose("剪切");
        Assert.Empty(model.Draft);
        await Open();
        Assert.False(Item("复制").IsEnabled);
        Assert.False(Item("剪切").IsEnabled);
        Assert.False(Item("删除").IsEnabled);
        Assert.False(Item("全选").IsEnabled);
        await Choose("粘贴");
        Assert.Equal(text, model.Draft);
        await Open();
        await Choose("全选");
        Assert.Equal(text, input.SelectedText);
        await Open();
        await Choose("删除");
        Assert.Empty(model.Draft);
        await Open();
        await Choose("撤销");
        Assert.Equal(text, model.Draft);
        await Open();
        await Choose("重做");
        Assert.Empty(model.Draft);
        Assert.Equal(0, sent);
        await Open();
        composer.SetLoggedIn(false);
        Assert.False(menu.IsOpen);

        MenuItem Item(string label) => Assert.Single(menu.Items.OfType<MenuItem>(), i => Equals(i.Header, label));

        async Task Open()
        {
            Point point = input.TranslatePoint(new Point(11, input.Bounds.Height / 2), host.Window)!.Value;
            await Click(point, MouseButton.Right);
            Assert.True(menu.IsOpen);
        }

        async Task Choose(string label)
        {
            MenuItem item = Item(label);
            Assert.True(item.IsEnabled, label);
            await Click(host.Hover(item), MouseButton.Left);
            Assert.False(menu.IsOpen);
            Assert.True(input.IsFocused, label);
        }

        async Task Click(Point point, MouseButton mouse)
        {
            host.Window.MouseMove(point);
            host.Window.MouseDown(point, mouse);
            host.Window.MouseUp(point, mouse);
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
            host.Window.UpdateLayout();
        }
    });
}
