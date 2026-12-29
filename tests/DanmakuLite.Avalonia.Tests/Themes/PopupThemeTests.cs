using Avalonia.Controls.Primitives;
using DanmakuLite.Desktop.Controls;
using static DanmakuLite.Desktop.Tests.Themes.ThemeHost;

namespace DanmakuLite.Desktop.Tests.Themes;

[Collection(nameof(UiCollection))]
public sealed class PopupThemeTests(UiHost ui)
{
    [Fact]
    public Task ContextMenuRendersItsIconsChecksSeparatorsAndSubmenus() => ui.RunAsync(async () =>
    {
        Button anchor = new() { Content = "更多" };
        using ThemeHost host = new(anchor, 380, 300);
        MenuItem child = Ui.Menu("拆为独立面板", () => { });
        MenuItem expand = new() { Header = "弹幕", ItemsSource = new[] { child } };
        MenuItem checkedItem = new()
        {
            Header = "窗口置顶",
            ToggleType = MenuItemToggleType.CheckBox,
            IsChecked = true
        };
        MenuItem disabled = Ui.Menu("复制文本", () => { }, "\uE8C8", enabled: false);
        Separator split = new();
        ContextMenu menu = new() { ItemsSource = new Control[] { checkedItem, split, disabled, expand } };
        menu.Open(anchor);
        try
        {
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
            Assert.True(menu.IsOpen);
            Assert.InRange(menu.Bounds.Width, 154, 300);
            Assert.Equal(9, split.Bounds.Height);
            Assert.Equal(32, checkedItem.Bounds.Height);
            Assert.True(Part<Avalonia.Controls.Shapes.Path>(checkedItem, "Check").IsVisible);
            Assert.False(Part<Avalonia.Controls.Shapes.Path>(checkedItem, "Arrow").IsVisible);
            Assert.True(Part<Avalonia.Controls.Shapes.Path>(expand, "Arrow").IsVisible);
            Assert.Equal(0.48, Part<Border>(disabled, "Row").Opacity);
            expand.IsSubMenuOpen = true;
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
            Assert.Equal(Palette.Current.AccentPanel.Color, ColorOf(expand.Background));
            Assert.Equal(32, child.Bounds.Height);
            Assert.True(child.IsEffectivelyVisible);
            expand.IsSubMenuOpen = false;
        }
        finally
        {
            menu.Close();
        }
        Assert.False(menu.IsOpen);
    });

    [Fact]
    public Task OpenFlyoutAndTooltipRenderInsideTheClientTheme() => ui.RunAsync(async () =>
    {
        Button anchor = new() { Content = "表情" };
        using ThemeHost host = new(anchor, 310, 240);
        TextBlock body = new() { Text = "选择表情" };
        Flyout flyout = new() { Content = body };
        flyout.ShowAt(anchor);
        try
        {
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
            FlyoutPresenter panel = Assert.IsType<FlyoutPresenter>(body.FindAncestorOfType<FlyoutPresenter>());
            Assert.Equal(Palette.Current.Panel.Color, ColorOf(panel.Background));
            Assert.Equal(new CornerRadius(12), panel.CornerRadius);
            Assert.True(body.Bounds.Width > 20);
        }
        finally
        {
            flyout.Hide();
        }
        ToolTip tip = new() { Content = "发送表情" };
        ToolTip.SetTip(anchor, tip);
        ToolTip.SetIsOpen(anchor, true);
        try
        {
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
            Assert.True(tip.Bounds.Height > 10);
            Assert.Equal(Palette.Current.FrameLine.Color, ColorOf(tip.BorderBrush));
        }
        finally
        {
            ToolTip.SetIsOpen(anchor, false);
        }
    });
}
