using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using DanmakuLite.Desktop.Controls;
using DanmakuLite.Desktop.Views.Composer;

namespace DanmakuLite.Desktop.Tests.Shell;

[Collection(nameof(UiCollection))]
public sealed class PopupDismissalTests(UiHost ui)
{
    [Theory]
    [InlineData("菜单")]
    [InlineData("预览")]
    [InlineData("下拉框")]
    public Task OutsideClickClosesThePopupAndReachesTheIntendedControlOnce(string kind) => ui.RunAsync(async () =>
    {
        MainWindow window = new(true, false);
        try
        {
            window.Show();
            await window.Ready;
            window.UpdateLayout();
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
            int clicks = 0;
            Button action = Ui.Button("操作", () => clicks++);
            action.HorizontalAlignment = HorizontalAlignment.Right;
            action.VerticalAlignment = VerticalAlignment.Top;
            ContextMenu? menu = null;
            ComposerFlyout flyout = new(new Border { Height = 60, Width = 100 });
            ComboBox picker = new() { ItemsSource = new[] { "甲", "乙" } };
            Button button = new() { Content = kind };
            Control anchor = kind == "下拉框" ? picker : button;
            anchor.HorizontalAlignment = HorizontalAlignment.Left;
            anchor.VerticalAlignment = VerticalAlignment.Center;
            button.Click += (_, _) =>
            {
                if (kind == "菜单")
                {
                    menu = Ui.OpenMenu(button, [Ui.Menu("测试", () => { })], below: true);
                }
                else
                {
                    flyout.ShowAt(button);
                }
            };
            bool IsOpen() => menu?.IsOpen == true || flyout.IsOpen || picker.IsDropDownOpen;
            Grid page = new()
            {
                Background = Brushes.Transparent,
                Margin = new Thickness(18),
                Children = { anchor, action }
            };
            window.SetPage(page);
            window.UpdateLayout();
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
            window.UpdateLayout();
            await Click(window, anchor);
            Assert.True(IsOpen());
            await Click(window, page, new Point(page.Bounds.Width - 20, page.Bounds.Height - 25));
            Assert.False(IsOpen());
            Assert.Equal(0, clicks);
            await Click(window, anchor);
            Assert.True(IsOpen());
            await Click(window, action);
            Assert.False(IsOpen());
            Assert.Equal(1, clicks);
            if (kind != "预览")
            {
                await Click(window, anchor);
                Assert.True(IsOpen());
                await Click(window, anchor);
                Assert.False(IsOpen());
            }
        }
        finally
        {
            window.Close();
        }
    });

    [Fact]
    public Task SmileyCanCloseItsOwnPickerAndClickingTheEditorReturnsFocus() => ui.RunAsync(async () =>
    {
        MainWindow window = new(true, false);
        try
        {
            window.Show();
            await window.Ready;
            window.UpdateLayout();
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
            ChatComposer composer = new(window.Context, new ChatViewModel())
            {
                VerticalAlignment = VerticalAlignment.Bottom
            };
            composer.SetLoggedIn(true);
            composer.Attach(SampleRoom.First, SampleRoom.First);
            composer.Input.Text = "保留我的草稿";
            window.SetPage(composer);
            window.UpdateLayout();
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
            Button smiley = Assert.Single(composer.GetVisualDescendants().OfType<Button>(),
                button => ToolTip.GetTip(button) is "直播间表情 · 点击表情直接发送");
            bool PickerOpen() => window.GetVisualDescendants().OfType<EmojiCatalog>().Any();
            await Click(window, smiley);
            Assert.True(PickerOpen());
            await Click(window, smiley);
            Assert.False(PickerOpen());
            await Click(window, smiley);
            Assert.True(PickerOpen());
            await Click(window, composer.Input);
            Assert.False(PickerOpen());
            Assert.True(composer.Input.IsFocused);
            Assert.Equal("保留我的草稿", composer.Input.Text);
        }
        finally
        {
            window.Close();
        }
    });

    private static async Task Click(Window window, Control target, Point? offset = null)
    {
        Point center = offset ?? new Point(target.Bounds.Width / 2, target.Bounds.Height / 2);
        Point point = target.TranslatePoint(center, window)!.Value;
        window.MouseMove(point);
        window.MouseDown(point, MouseButton.Left);
        window.MouseUp(point, MouseButton.Left);
        await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
        window.UpdateLayout();
    }
}
