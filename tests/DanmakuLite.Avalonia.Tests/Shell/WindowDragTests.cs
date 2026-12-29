using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using DanmakuLite.Desktop.Controls;
using DanmakuLite.Desktop.Shell;
using DanmakuLite.Desktop.Tests.Themes;
using DanmakuLite.Desktop.Views.Feed;

namespace DanmakuLite.Desktop.Tests.Shell;

[Collection(nameof(UiCollection))]
public sealed class WindowDragTests(UiHost ui)
{
    [Fact]
    public Task EditorButtonsHandlesAndTheirTemplatePartsKeepTheirGestures() => ui.Run(() =>
    {
        TextBlock label = new() { Text = "按钮" };
        Border grip = Ui.Grip("排序", StandardCursorType.SizeAll);
        StackPanel root = new()
        {
            Children =
            {
                new Button { Content = label }, new TextBox(), new SelectableTextBlock(), new ComboBox(),
                new CheckBox(), new Slider(), new ScrollBar(), new Thumb(), new GridSplitter(), grip
            }
        };
        using ThemeHost host = new(root, 320, 490);
        foreach (Control control in root.Children)
        {
            Assert.False(WindowDrag.CanStart(root, control, PointerType.Mouse));
        }
        Assert.False(WindowDrag.CanStart(root, label, PointerType.Mouse));
        Assert.False(WindowDrag.CanStart(root, grip.Child, PointerType.Mouse));
        Assert.False(WindowDrag.CanStart(root, new Border(), PointerType.Mouse));
        Assert.False(WindowDrag.CanStart(root, null, PointerType.Mouse));
        Assert.True(WindowDrag.CanStart(root, root, PointerType.Mouse));
    });

    [Fact]
    public Task BlankSpaceAndMessageBodiesStartMovingBeforeTheListCapturesTheMouse() => ui.RunAsync(async () =>
    {
        MainWindow window = new(true, false);
        try
        {
            window.Show();
            await window.Ready;
            window.UpdateLayout();
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
            window.UpdateLayout();
            WindowHeader header = window.Shell.Header;
            Assert.True(WindowDrag.CanStart(window, header, PointerType.Touch));
            Assert.False(WindowDrag.CanStart(window, header.Strip, PointerType.Mouse));
            MessageRow row = window.GetVisualDescendants().OfType<MessageRow>().First();
            Assert.True(WindowDrag.CanStart(window, row, PointerType.Mouse));
            Assert.False(WindowDrag.CanStart(window, row, PointerType.Touch));
            Assert.False(WindowDrag.CanStart(window, row, PointerType.Pen));

            Border space = new() { Background = Brushes.Transparent };
            window.SetPage(space);
            window.UpdateLayout();
            List<bool> handled = [];
            space.AddHandler(InputElement.PointerPressedEvent, (_, e) =>
            {
                Assert.Same(space, e.Source);
                Assert.True(e.Pointer.IsPrimary);
                Assert.True(WindowDrag.CanStart(window, space, e.Pointer.Type));
                Assert.Equal(1, e.ClickCount);
                handled.Add(e.Handled);
            }, RoutingStrategies.Tunnel, handledEventsToo: true);
            Point center = space.TranslatePoint(new Point(50, 50), window)!.Value;
            window.MouseMove(center);
            window.MouseDown(center, MouseButton.Left);
            window.MouseUp(center, MouseButton.Left);
            window.MouseDown(center, MouseButton.Right);
            window.MouseUp(center, MouseButton.Right);
            Assert.Equal([true, false], handled);
        }
        finally
        {
            window.Close();
        }
    });
}
