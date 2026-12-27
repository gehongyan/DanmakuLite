using System.Windows;
using System.Windows.Controls;
using DanmakuLite.Bilibili.Api;
using DanmakuLite.Controls;
using DanmakuLite.Tests.Views;

namespace DanmakuLite.Tests.Controls;

[Collection(nameof(WpfCollection))]
public sealed class RoomDetailsTests(WpfTestHost host)
{
    private static readonly Room Room = new(101, 7, "模拟主播", "一起听歌", true, null) { Area = "音乐" };

    private static void Layout(FrameworkElement element, int width)
    {
        Size size = new(width, 52);
        element.Measure(size);
        element.Arrange(new Rect(size));
        element.UpdateLayout();
    }

    [Fact]
    public Task HeaderUsesRemainingSpaceAndRetainsFullHoverTextWhenActionsTakeMoreRoom() => host.RunAsync(() =>
    {
        RoomDetails details = new();
        StackPanel buttons = new()
        { Width = 150 };
        DockPanel header = new()
        { Children = { buttons, new Button { Width = 140 }, details } };
        Border body = Assert.IsType<Border>(details.Children[0]);
        details.SetRoom(Room);
        Layout(header, 520);
        Assert.Equal(Visibility.Visible, body.Visibility);
        Assert.Equal("一起听歌", details.Title.Text);
        Assert.Equal("音乐", details.Area.Text);
        Assert.Equal(TextTrimming.CharacterEllipsis, details.Title.TextTrimming);
        buttons.Width = 300;
        Layout(header, 520);
        Assert.Equal(Visibility.Collapsed, body.Visibility);
        details.SetRoom(Room with { Title = "新标题\r\n下半场", Area = "演奏" });
        TextBlock hint = details.Hint("点击切换直播间");
        Assert.Equal("模拟主播 · 101\n新标题 下半场\n演奏\n点击切换直播间", hint.Text);
        Assert.Equal(TextWrapping.Wrap, hint.TextWrapping);
        Layout(header, 720);
        Assert.Equal(Visibility.Visible, body.Visibility);
        Assert.Equal("新标题 下半场", details.Title.Text);
        Assert.Equal("演奏", details.Area.Text);
    });

    [Fact]
    public Task MissingMetadataAndLeavingTheRoomDoNotLeakPreviousTitles() => host.RunAsync(() =>
    {
        RoomDetails details = new();
        Layout(details, 250);
        details.SetRoom(Room);
        details.SetRoom(Room with { Title = "", Area = "闲聊" });
        Assert.Equal(Visibility.Collapsed, details.Title.Visibility);
        Assert.Equal(Visibility.Visible, details.Area.Visibility);
        Assert.Equal("模拟主播 · 101\n闲聊", details.Hint().Text);
        details.SetRoom(Room with { Title = "夜聊", Area = "" });
        Assert.Equal(Visibility.Visible, details.Title.Visibility);
        Assert.Equal(Visibility.Collapsed, details.Area.Visibility);
        Assert.Equal("模拟主播 · 101\n夜聊", details.Hint().Text);
        details.SetRoom(null);
        Assert.Equal(Visibility.Collapsed, details.Children[0].Visibility);
        Assert.Equal("点击打开直播间", details.Hint("点击打开直播间").Text);
    });
}
