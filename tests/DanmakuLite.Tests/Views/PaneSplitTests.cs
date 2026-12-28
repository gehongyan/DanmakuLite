using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using DanmakuLite.Models.Layout;
using DanmakuLite.Themes;
using DanmakuLite.Views.Workspace;

namespace DanmakuLite.Tests.Views;

[Collection(nameof(WpfCollection))]
public sealed class PaneSplitTests(WpfTestHost host)
{
    private static PaneSplit Create(bool rows, Action<double> save)
    {
        PaneNode node = new(FeedGroup.None, new(FeedGroup.Chat), new(FeedGroup.Gift), rows, 0.6);
        PaneSplit split = new(node, FeedGroup.All, new Border(), new Border(), save);
        Arrange(split);
        return split;
    }

    private static void Arrange(PaneSplit split)
    {
        Size size = new(906, 506);
        split.Measure(size);
        split.Arrange(new Rect(size));
        split.UpdateLayout();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task GripUsesTheThemeAndOnlyExtendsIntoUnusedSpace(bool rows) => host.RunTaskAsync(async () =>
    {
        using HwndSource source = new(new HwndSourceParameters("Divider hit testing") { WindowStyle = 0 });
        PaneSplit split = Create(rows, _ => { });
        split.Width = 906;
        split.Height = 506;
        source.RootVisual = split;
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        GridSplitter divider = Assert.Single(split.Children.OfType<GridSplitter>());
        Border first = Assert.IsType<Border>(split.Children[0]);
        Assert.Equal(rows ? Cursors.SizeNS : Cursors.SizeWE, divider.Cursor);
        Assert.True(divider.Focusable);
        Assert.Contains(rows ? "上下" : "左右", AutomationProperties.GetName(divider));
        Assert.Equal(WorkspaceViewport.Divider,
            rows ? split.RowDefinitions[1].ActualHeight : split.ColumnDefinitions[1].ActualWidth);
        Assert.Equal(10, rows ? divider.ActualHeight : divider.ActualWidth);

        Point Hit(double offset) =>
            divider.TranslatePoint(rows ? new Point(40, offset) : new Point(offset, 40), split);

        foreach (double offset in new[] { 1d, 5d, 9d })
        {
            FrameworkElement hit = Assert.IsAssignableFrom<FrameworkElement>(split.InputHitTest(Hit(offset)));
            Assert.Same(divider, hit.TemplatedParent);
        }

        first.Background = Brushes.Transparent;
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        Assert.Same(first, split.InputHitTest(Hit(1)));
        foreach (bool light in new[] { true, false })
        {
            ThemePalette.Apply(split, light);
            Assert.Same(split.FindResource("Line"), divider.Background);
            Assert.Same(split.FindResource("Handle"), divider.Foreground);
        }
    });

    [Theory]
    [InlineData(false, Key.Right)]
    [InlineData(true, Key.Down)]
    public Task ArrowKeysSaveOnceAndHomeBalancesWithoutTakingEnter(bool rows, Key key) => host.RunAsync(() =>
    {
        using HwndSource source = new(new HwndSourceParameters("Divider keys") { WindowStyle = 0 });
        List<double> saved = [];
        PaneSplit split = Create(rows, saved.Add);
        GridSplitter divider = Assert.Single(split.Children.OfType<GridSplitter>());
        double total = rows ? 500 : 900;
        double First() => rows ? split.RowDefinitions[0].ActualHeight : split.ColumnDefinitions[0].ActualWidth;
        for (int step = 1; step <= 2; step++)
        {
            KeyEventArgs press = new(Keyboard.PrimaryDevice, source, 0, key)
            {
                RoutedEvent = Keyboard.PreviewKeyDownEvent
            };
            divider.RaiseEvent(press);
            Assert.False(press.Handled);
            press.RoutedEvent = Keyboard.KeyDownEvent;
            divider.RaiseEvent(press);
            Arrange(split);
            Assert.Equal(0.6 * total + 4 * step, First(), 4);
        }
        Assert.Empty(saved);
        divider.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, key)
        {
            RoutedEvent = Keyboard.KeyUpEvent
        });
        Assert.Equal(First() / total, Assert.Single(saved), 6);

        KeyEventArgs enter = new(Keyboard.PrimaryDevice, source, 0, Key.Enter)
        {
            RoutedEvent = Keyboard.PreviewKeyDownEvent
        };
        divider.RaiseEvent(enter);
        Assert.False(enter.Handled);
        Assert.Single(saved);
        KeyEventArgs home = new(Keyboard.PrimaryDevice, source, 0, Key.Home)
        {
            RoutedEvent = Keyboard.PreviewKeyDownEvent
        };
        divider.RaiseEvent(home);
        Arrange(split);
        Assert.True(home.Handled);
        Assert.Equal(total / 2, First());
        Assert.Equal(2, saved.Count);
        Assert.Equal(0.5, saved[^1]);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task LosingFocusBeforeKeyUpStillSavesTheNewRatioOnce(bool rows) => host.RunAsync(() =>
    {
        using HwndSource source = new(new HwndSourceParameters("Divider focus") { WindowStyle = 0 });
        List<double> saved = [];
        PaneSplit split = Create(rows, saved.Add);
        GridSplitter divider = Assert.Single(split.Children.OfType<GridSplitter>());
        Key key = rows ? Key.Up : Key.Left;
        KeyEventArgs press = new(Keyboard.PrimaryDevice, source, 0, key)
        {
            RoutedEvent = Keyboard.PreviewKeyDownEvent
        };
        divider.RaiseEvent(press);
        press.RoutedEvent = Keyboard.KeyDownEvent;
        divider.RaiseEvent(press);
        divider.RaiseEvent(new KeyboardFocusChangedEventArgs(Keyboard.PrimaryDevice, 0, divider, null)
        {
            RoutedEvent = Keyboard.LostKeyboardFocusEvent
        });
        press.RoutedEvent = Keyboard.KeyUpEvent;
        press.Handled = false;
        divider.RaiseEvent(press);
        Assert.Equal(0.6 - 4d / (rows ? 500 : 900), Assert.Single(saved), 6);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task DragMovesTheDividerLiveButOnlySavesTheCommittedRatio(bool rows) => host.RunAsync(() =>
    {
        List<double> saved = [];
        PaneSplit split = Create(rows, saved.Add);
        GridSplitter divider = Assert.Single(split.Children.OfType<GridSplitter>());
        double total = rows ? 500 : 900;
        double x = rows ? 0 : 27;
        double y = rows ? 27 : 0;
        double First() => rows ? split.RowDefinitions[0].ActualHeight : split.ColumnDefinitions[0].ActualWidth;
        foreach (bool canceled in new[] { true, false })
        {
            divider.RaiseEvent(new DragStartedEventArgs(0, 0) { RoutedEvent = Thumb.DragStartedEvent });
            divider.RaiseEvent(new DragDeltaEventArgs(x, y) { RoutedEvent = Thumb.DragDeltaEvent });
            Arrange(split);
            Assert.Equal(0.6 * total + 27, First(), 4);
            Assert.Empty(saved);
            divider.RaiseEvent(new DragCompletedEventArgs(x, y, canceled) { RoutedEvent = Thumb.DragCompletedEvent });
            Arrange(split);
            if (canceled)
            {
                Assert.Equal(0.6 * total, First(), 4);
                Assert.Empty(saved);
            }
        }
        Assert.Equal(0.6 + 27 / total, Assert.Single(saved), 6);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task OnlyLeftDoubleClickBalancesThePanes(bool rows) => host.RunAsync(() =>
    {
        List<double> saved = [];
        PaneSplit split = Create(rows, saved.Add);
        GridSplitter divider = Assert.Single(split.Children.OfType<GridSplitter>());
        divider.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Right)
        {
            RoutedEvent = Control.PreviewMouseDoubleClickEvent
        });
        Assert.Empty(saved);
        MouseButtonEventArgs left = new(Mouse.PrimaryDevice, 0, MouseButton.Left)
        {
            RoutedEvent = Control.PreviewMouseDoubleClickEvent
        };
        divider.RaiseEvent(left);
        Arrange(split);
        Assert.True(left.Handled);
        Assert.Equal(0.5, Assert.Single(saved));
        if (rows)
        {
            Assert.Equal(split.RowDefinitions[0].ActualHeight, split.RowDefinitions[2].ActualHeight);
        }
        else
        {
            Assert.Equal(split.ColumnDefinitions[0].ActualWidth, split.ColumnDefinitions[2].ActualWidth);
        }
    });
}
