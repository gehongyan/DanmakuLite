using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Media;
using DanmakuLite.Desktop.Controls;
using DanmakuLite.Desktop.Shell;
using DanmakuLite.Desktop.Views.Composer;
using static DanmakuLite.Desktop.Tests.Themes.ThemeHost;

namespace DanmakuLite.Desktop.Tests.Themes;

[Collection(nameof(UiCollection))]
public sealed class PopupThemeTests(UiHost ui)
{
    [Fact]
    public Task MiniComposerKeepsTheSmileyAndDraftWithoutResizingForThePopup() => ui.RunAsync(async () =>
    {
        using ClientContext context = new(true, 1024, 800, play: false);
        ChatComposer composer = new(context, new ChatViewModel());
        using ThemeHost host = new(composer, 238, 52);
        composer.Attach(10, 20);
        composer.Configure(false, true);
        composer.SetLoggedIn(true);
        composer.Input.Text = "临时草稿";
        composer.SetLengthLimit(40);
        host.Window.UpdateLayout();
        Button smiley = Assert.Single(composer.GetVisualDescendants().OfType<Button>(),
            x => ToolTip.GetTip(x) is "直播间表情 · 点击表情直接发送");
        Assert.True(smiley.IsEffectivelyVisible && smiley.IsEffectivelyEnabled);
        Assert.True(composer.Input.Bounds.Width >= 100);
        composer.SetTranslation((text, _) => Task.FromResult(text), google: false);
        host.Window.UpdateLayout();
        Assert.True(composer.Input.Bounds.Width >= 94);
        Assert.Equal(26, smiley.Bounds.Width);
        UiHost.Render(host.Window, "mini-smiley");
        Point at = host.Hover(smiley);
        host.Window.MouseDown(at, MouseButton.Left);
        host.Window.MouseUp(at, MouseButton.Left);
        await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
        Assert.Equal(new Size(238, 52), host.Window.ClientSize);
        Assert.Single(host.Window.GetVisualDescendants().OfType<EmojiCatalog>());
        composer.Configure(false, false);
        await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
        Assert.Empty(host.Window.GetVisualDescendants().OfType<EmojiCatalog>());
        Assert.Equal("临时草稿", composer.Input.Text);
    });

    [Theory]
    [InlineData(240)]
    [InlineData(336)]
    [InlineData(790)]
    public Task EmojiFlyoutAlignsToTheRightOfTheSmiley(int width) => ui.RunAsync(async () =>
    {
        Button smiley = new()
        {
            Height = 30,
            Width = 30,
            Margin = new Thickness(0, 0, 62, 12),
            HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right,
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Bottom
        };
        using ThemeHost host = new(smiley, width, 460);
        host.Window.Position = new PixelPoint(120, 180);
        using ClientContext context = new(true, 1024, 800, play: false);
        EmojiCatalog catalog = new(context.Images);
        ComposerFlyout flyout = new(catalog);
        try
        {
            flyout.ShowAt(smiley);
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
            var panel = Assert.IsType<FlyoutPresenter>(catalog.FindAncestorOfType<FlyoutPresenter>());
            // Headless 没有原生弹窗，覆盖层最多占满客户区。Win32 允许面板宽于窗口。
            bool confined = TopLevel.GetTopLevel(panel) == host.Window && width < 268;
            Assert.Equal(confined ? width : 268, panel.Bounds.Width);
            PixelPoint anchor = smiley.PointToScreen(new Point(smiley.Bounds.Width, 0));
            PixelPoint bottomRight = panel.PointToScreen(new Point(panel.Bounds.Width, panel.Bounds.Height));
            Assert.Equal(confined ? host.Window.PointToScreen(new Point(width, 0)).X : anchor.X, bottomRight.X);
            Assert.Equal(anchor.Y - 4, bottomRight.Y);
        }
        finally
        {
            flyout.Hide();
        }
    });

    [Fact]
    public Task TrayMenuCentersNativeIconAndLabelAcrossPointerStates() => ui.Run(() =>
    {
        TrayAction action = new("显示窗口", "\uE923", () => { });
        MenuItem item = new() { Header = action.Header, DataContext = action };
        MenuFlyoutPresenter tray = new() { ItemsSource = new Control[] { item, new Separator() } };
        using ThemeHost host = new(tray, 146, 49);
        TextBlock icon = Part<TextBlock>(item, "Glyph");
        ContentPresenter label = Part<ContentPresenter>(item, "PART_HeaderPresenter");
        Assert.Equal(action.Glyph, icon.Text);
        Assert.Equal(Palette.Current.Mint.Color, ColorOf(icon.Foreground));
        Assert.Equal(30, item.Bounds.Height);
        Assert.Equal(26, label.Bounds.Left);
        Assert.InRange(Math.Abs(icon.Bounds.Center.Y - label.Bounds.Center.Y), 0, 0.5);
        Point point = host.Hover(item);
        Assert.Equal(Palette.Current.AccentPanel.Color, ColorOf(item.Background));
        host.Window.MouseDown(point, MouseButton.Left);
        Assert.Equal(Palette.Current.AccentPanel.Color, ColorOf(item.Background));
        UiHost.Render(host.Window, "tray");
        host.Window.MouseUp(point, MouseButton.Left);
    });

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
    public Task LongTooltipTextWrapsInsideTheFrameWithoutChangingRichContent() => ui.RunAsync(async () =>
    {
        Button anchor = new();
        using ThemeHost host = new(anchor, 580, 210);
        ToolTip tip = new() { Content = "历史上限" };
        ToolTip.SetTip(anchor, tip);
        ToolTip.SetIsOpen(anchor, true);
        try
        {
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
            double singleLine = tip.Bounds.Height;
            Assert.True(singleLine > 0);
            string[] hints = [HistoryLimits.Hint, HistoryLimits.MinimumHint, "C:\\Models\\" + new string('A', 120)];
            foreach (string message in hints)
            {
                tip.Content = message;
                await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
                TextBlock text = Assert.Single(tip.GetVisualDescendants().OfType<TextBlock>());
                Assert.Equal(message, text.Text);
                Assert.Equal(TextWrapping.Wrap, text.TextWrapping);
                Assert.Equal(TextTrimming.None, text.TextTrimming);
                Assert.InRange(tip.Bounds.Width, 1, 420);
                Assert.True(tip.Bounds.Height > singleLine + 10);
                Assert.InRange(text.Bounds.Height, 1, tip.Bounds.Height - 11);
            }
            Border preview = new() { Width = 100, Height = 60 };
            tip.Content = preview;
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
            Assert.Same(preview, Part<ContentPresenter>(tip, "PART_ContentPresenter").Child);
            Assert.Equal(new Size(100, 60), preview.Bounds.Size);
        }
        finally
        {
            ToolTip.SetIsOpen(anchor, false);
        }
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
