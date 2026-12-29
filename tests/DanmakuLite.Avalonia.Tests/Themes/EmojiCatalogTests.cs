using Avalonia.Automation;
using Avalonia.Input;
using Avalonia.Interactivity;
using DanmakuLite.Bilibili.Api;
using DanmakuLite.Desktop.Controls;
using DanmakuLite.Desktop.Controls.Images;
using DanmakuLite.Desktop.Shell;
using DanmakuLite.Desktop.Views.Composer;

namespace DanmakuLite.Desktop.Tests.Themes;

[Collection(nameof(UiCollection))]
public sealed class EmojiCatalogTests(UiHost ui)
{
    [Fact]
    public Task SearchKeepsItsPositionAndOnlyVisibleRowsCreateImages() => ui.RunAsync(async () =>
    {
        using ClientContext context = new(true, 1024, 800);
        EmojiCatalog catalog = new(context.Images);
        using ThemeHost host = new(catalog, 268, 304);
        LiveEmoticon[] items = Enumerable.Range(0, 500)
            .Select(i => new LiveEmoticon("收藏集", "模拟表情" + i, "demo" + i, null, 3, isPersonal: true))
            .ToArray();
        catalog.ShowItems(items);
        await Flush(host.Window);
        SegmentPicker tabs = Assert.Single(catalog.GetVisualDescendants().OfType<SegmentPicker>());
        Assert.Equal(3, tabs.SelectedIndex);
        Assert.False(tabs[2].IsVisible);
        TextBox query = Assert.Single(catalog.GetVisualDescendants().OfType<TextBox>());
        query.Focus();
        Point? start = query.TranslatePoint(default, host.Window);
        Assert.NotNull(start);
        UiHost.Render(host.Window, "emoji-packs");
        query.Text = "模拟表情";
        await Flush(host.Window);
        ListBox rows = VisibleList(catalog);
        Assert.Equal(125, rows.ItemCount);
        Assert.InRange(VisibleImages(catalog), 4, 48);
        rows.ScrollIntoView(124);
        await Flush(host.Window);
        Assert.InRange(VisibleImages(catalog), 4, 48);
        query.Text = "499";
        await Flush(host.Window);
        Assert.Equal(start, query.TranslatePoint(default, host.Window));
        Assert.True(query.IsFocused);
        Assert.Equal(1, rows.ItemCount);
        Assert.Equal(1, VisibleImages(catalog));
        Button last = Assert.Single(VisibleButtons(catalog));
        Assert.Equal("模拟表情499", AutomationProperties.GetName(last));
        Assert.Equal(44, last.Bounds.Height);
        LiveEmoticon? selected = null;
        catalog.Selected += value => selected = value;
        Point point = host.Hover(last);
        UiHost.Render(host.Window, "emoji-hover");
        host.Window.MouseDown(point, MouseButton.Left);
        Assert.Null(selected);
        UiHost.Render(host.Window, "emoji-pressed");
        host.Window.MouseUp(point, MouseButton.Left);
        Assert.Same(items[^1], selected);
        query.Clear();
        await Flush(host.Window);
        Click(Assert.Single(VisibleButtons(catalog)));
        await Flush(host.Window);
        Assert.False(query.IsEffectivelyVisible);
        Assert.Equal(125, VisibleList(catalog).ItemCount);
        Button back = Assert.Single(catalog.GetVisualDescendants().OfType<Button>(),
            b => ToolTip.GetTip(b) as string == "返回表情包");
        Click(back);
        await Flush(host.Window);
        Assert.True(query.IsEffectivelyVisible);
        Assert.Equal(1, VisibleList(catalog).ItemCount);
    });

    [Fact]
    public Task CategoryAvailabilityAndReloadFollowRoomPermissions() => ui.RunAsync(async () =>
    {
        using ClientContext context = new(true, 1024, 800);
        EmojiCatalog catalog = new(context.Images);
        using ThemeHost host = new(catalog, 268, 254);
        SegmentPicker tabs = Assert.Single(catalog.GetVisualDescendants().OfType<SegmentPicker>());
        Assert.False(tabs.IsEnabled);
        catalog.ShowItems([
            new LiveEmoticon("通用包", "鼓掌", "a", null),
            new LiveEmoticon("房间", "加油", "b", null, category: EmoticonCategory.Room),
            new LiveEmoticon("充电", "星星", "c", null, category: EmoticonCategory.Charge)
        ]);
        await Flush(host.Window);
        Assert.True(tabs[2].IsVisible);
        Assert.Equal(0, tabs.SelectedIndex);
        Click(tabs[2]);
        await Flush(host.Window);
        Assert.Equal("星星", AutomationProperties.GetName(Assert.Single(VisibleButtons(catalog))));
        bool refreshed = false;
        catalog.Reload += () => refreshed = true;
        Click(Assert.Single(catalog.GetVisualDescendants().OfType<Button>(),
            button => ToolTip.GetTip(button) as string == "重新加载表情"));
        Assert.True(refreshed);
        catalog.Reset(forgetSelection: false);
        catalog.ShowItems([new LiveEmoticon("通用包", "鼓掌", "a", null)]);
        await Flush(host.Window);
        Assert.False(tabs[2].IsVisible);
        Assert.Equal(0, tabs.SelectedIndex);
        Assert.Equal("鼓掌", AutomationProperties.GetName(Assert.Single(VisibleButtons(catalog))));
    });

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    private static ListBox VisibleList(Control catalog) =>
        Assert.Single(catalog.GetVisualDescendants().OfType<ListBox>(), list => list.IsEffectivelyVisible);

    private static int VisibleImages(Control catalog) =>
        catalog.GetVisualDescendants().OfType<EmojiImage>().Count(item => item.IsEffectivelyVisible);

    private static IEnumerable<Button> VisibleButtons(Control catalog) =>
        catalog.GetVisualDescendants().OfType<Button>()
            .Where(b => b.IsEffectivelyVisible && b.Classes.Contains("emote"));

    private static async Task Flush(Window window)
    {
        window.UpdateLayout();
        await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
        window.UpdateLayout();
    }
}
