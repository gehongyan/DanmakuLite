using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using DanmakuLite.Themes;
using DanmakuLite.Views;

namespace DanmakuLite.Tests.Views;

[Collection(nameof(WpfCollection))]
public sealed class RoomMenuTests(WpfTestHost host)
{
    private static void Click(MenuItem item) => item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task MenuUsesWindowPaletteAndFitsNarrowWindows(bool light) => host.RunAsync(() =>
    {
        var menu = new RoomMenu(() => 101, _ => { }, (_, _) => { });
        ThemePalette.Apply(menu, light);
        menu.Measure(new Size(240, double.PositiveInfinity));
        menu.Arrange(new Rect(menu.DesiredSize));
        menu.UpdateLayout();
        Assert.InRange(menu.ActualWidth, 80, 239);
        Assert.Same(menu.FindResource("Ink"), menu.CopyLinkItem.Foreground);
        Assert.True(menu.CopyLinkItem.ActualHeight > 0);
        Assert.Equal(0, menu.RestoreItem.ActualHeight);
    });

    [Fact]
    public Task AvatarAndMenuReadTheCurrentRoomAtClickTime() => host.RunAsync(() =>
    {
        StrongBox<long?> currentRoom = new(101);
        var opened = new List<string>();
        var copied = new List<string>();
        var menu = new RoomMenu(() => currentRoom.Value, opened.Add, (text, _) => copied.Add(text));
        Assert.Equal(Visibility.Collapsed, menu.RestoreItem.Visibility);

        menu.OpenRoom();
        currentRoom.Value = 9876543210;
        Click(menu.OpenRoomItem);
        Click(menu.CopyLinkItem);
        Click(menu.CopyNumberItem);
        Assert.Equal(["https://live.bilibili.com/101", "https://live.bilibili.com/9876543210"], opened);
        Assert.Equal(["https://live.bilibili.com/9876543210", "9876543210"], copied);

        currentRoom.Value = null;
        menu.OpenRoom();
        Click(menu.CopyLinkItem);
        currentRoom.Value = 0;
        Click(menu.OpenRoomItem);
        Click(menu.CopyNumberItem);
        Assert.Equal(2, opened.Count);
        Assert.Equal(2, copied.Count);
    });

    [Fact]
    public Task MiniMenuCanRestoreWithoutOpeningOrCopyingAnything() => host.RunAsync(() =>
    {
        int restored = 0;
        var menu = new RoomMenu(() => 101, _ => Assert.Fail("不应打开浏览器"),
            (_, _) => Assert.Fail("不应写入剪贴板"), () => restored++);
        Assert.Equal(Visibility.Visible, menu.RestoreItem.Visibility);
        Click(menu.RestoreItem);
        Assert.Equal(1, restored);
    });
}
