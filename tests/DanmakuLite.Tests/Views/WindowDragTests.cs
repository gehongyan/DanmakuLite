using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using DanmakuLite.Views;

namespace DanmakuLite.Tests.Views;

[Collection(nameof(WpfCollection))]
public sealed class WindowDragTests(WpfTestHost host)
{
    [Fact]
    public Task EmptySpaceAndMessageTextInsideScrollableRowsAllowDragging() => host.RunAsync(() =>
    {
        Run message = new("晚上好");
        TextBlock label = new(message);
        ListBoxItem row = new()
        { Content = label };
        ListBox feed = new()
        { Items = { row } };
        Grid root = new()
        { Children = { feed } };
        root.Measure(new Size(240, 160));
        root.Arrange(new Rect(root.DesiredSize));
        root.UpdateLayout();

        Assert.True(WindowDrag.CanStart(root, root));
        Assert.True(WindowDrag.CanStart(root, feed));
        Assert.True(WindowDrag.CanStart(root, row));
        Assert.True(WindowDrag.CanStart(root, label));
        Assert.True(WindowDrag.CanStart(root, message));
    });

    [Fact]
    public Task LinksAndButtonContentsDoNotDragTheWindow() => host.RunAsync(() =>
    {
        Run linkText = new("链接");
        TextBlock description = new(new Hyperlink(linkText));
        TextBlock icon = new()
        { Text = "字幕" };
        StackPanel toolbar = new()
        { Children = { description, new Button { Content = icon } } };
        Border root = new()
        { Child = new ScrollViewer { Content = toolbar } };
        root.Measure(new Size(336, 448));
        root.Arrange(new Rect(root.DesiredSize));
        root.UpdateLayout();

        Assert.True(WindowDrag.CanStart(root, description));
        Assert.False(WindowDrag.CanStart(root, linkText));
        Assert.False(WindowDrag.CanStart(root, icon));
    });

    [Fact]
    public Task InputAndScrollingControlsKeepTheirOwnGestures() => host.RunAsync(() =>
    {
        Grid root = new();
        UIElement[] controls =
        [
            new TextBox(), new PasswordBox(), new ComboBox(), new CheckBox(), new RadioButton(),
            new Slider(), new ScrollBar(), new Thumb(), new Popup()
        ];
        foreach (UIElement control in controls)
        {
            root.Children.Add(control);
            Assert.False(WindowDrag.CanStart(root, control), control.GetType().Name);
        }
    });

    [Fact]
    public Task DetachedContentCannotMoveAnotherWindow() => host.RunAsync(() =>
    {
        Grid root = new();
        TextBlock detached = new();
        Border other = new()
        { Child = detached };
        Assert.True(WindowDrag.CanStart(other, detached));
        Assert.False(WindowDrag.CanStart(root, detached));
        Assert.False(WindowDrag.CanStart(root, null));
    });
}
