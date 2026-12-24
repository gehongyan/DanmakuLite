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
        var message = new Run("晚上好");
        var label = new TextBlock(message);
        var row = new ListBoxItem { Content = label };
        var feed = new ListBox { Items = { row } };
        var root = new Grid { Children = { feed } };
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
        var linkText = new Run("链接");
        var description = new TextBlock(new Hyperlink(linkText));
        var icon = new TextBlock { Text = "字幕" };
        var toolbar = new StackPanel { Children = { description, new Button { Content = icon } } };
        var root = new Border { Child = new ScrollViewer { Content = toolbar } };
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
        var root = new Grid();
        UIElement[] controls =
        [
            new TextBox(), new PasswordBox(), new ComboBox(), new CheckBox(), new RadioButton(),
            new Slider(), new ScrollBar(), new Thumb(), new Popup()
        ];
        foreach (var control in controls)
        {
            root.Children.Add(control);
            Assert.False(WindowDrag.CanStart(root, control), control.GetType().Name);
        }
    });

    [Fact]
    public Task DetachedContentCannotMoveAnotherWindow() => host.RunAsync(() =>
    {
        var root = new Grid();
        var detached = new TextBlock();
        var other = new Border { Child = detached };
        Assert.True(WindowDrag.CanStart(other, detached));
        Assert.False(WindowDrag.CanStart(root, detached));
        Assert.False(WindowDrag.CanStart(root, null));
    });
}
