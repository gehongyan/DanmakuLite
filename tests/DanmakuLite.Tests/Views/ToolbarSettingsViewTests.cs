using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using DanmakuLite.Models;
using DanmakuLite.Models.Settings;
using DanmakuLite.Views.Toolbar;

namespace DanmakuLite.Tests.Views;

[Collection(nameof(WpfCollection))]
public sealed class ToolbarSettingsViewTests(WpfTestHost host)
{
    private static Grid Row(ToolbarSettingsView view, int index) => (Grid)view.ShortcutRows.Children[index];
    private static TextBlock Label(Grid row) => (TextBlock)((StackPanel)row.Children[1]).Children[1];
    private static Button Up(Grid row) => (Button)row.Children[2];
    private static Button Down(Grid row) => (Button)row.Children[3];
    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
    private static IEnumerable<RadioButton> Choices(Grid row) =>
        ((UniformGrid)((Border)row.Children[4]).Child).Children.Cast<RadioButton>();

    private static void Select(Grid row, ToolbarVisibility mode)
    {
        RadioButton option = Choices(row).Single(button => (ToolbarVisibility)button.Tag == mode);
        option.IsChecked = true;
        option.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
    }

    private static void Arrange(ToolbarSettingsView view, int width)
    {
        view.ShortcutsToggle.IsChecked = true;
        view.Measure(new Size(width, 1200));
        view.Arrange(new Rect(0, 0, width, 1200));
        view.UpdateLayout();
    }

    [Fact]
    public Task ShortcutNamesAreNonInteractiveAndAllItemsCanMoveToOverflow() => host.RunAsync(() =>
    {
        AppSettings settings = new();
        ToolbarItem[] original = settings.Toolbar;
        ToolbarSettingsView view = new();
        int changes = 0;
        view.Changed += () => changes++;
        view.Open(settings);
        Assert.Equal("快捷按钮", view.ShortcutsToggle.Content);
        Assert.Equal(Visibility.Collapsed, view.ShortcutOptions.Visibility);
        Assert.False(view.ResetShortcuts.IsEnabled);
        Assert.Equal(Enum.GetValues<ToolbarAction>().Length, view.ShortcutRows.Children.Count);
        Arrange(view, 290);
        for (int i = 0; i < original.Length; i++)
        {
            Grid row = Row(view, i);
            StackPanel caption = Assert.IsType<StackPanel>(row.Children[1]);
            Assert.Equal(Orientation.Horizontal, caption.Orientation);
            Assert.False(caption.IsHitTestVisible);
            Assert.Collection(caption.Children.Cast<UIElement>(),
                icon => Assert.False(string.IsNullOrWhiteSpace(Assert.IsType<TextBlock>(icon).Text)),
                name => Assert.Equal(original[i].Label, Assert.IsType<TextBlock>(name).Text));
            TextBlock label = Label(row);
            Assert.False(label.Focusable);
            Point center = label.TranslatePoint(new Point(label.ActualWidth / 2, label.ActualHeight / 2), row);
            Assert.Null(row.InputHitTest(center));
            Assert.Equal(original[i].Visibility, Assert.Single(Choices(row), button => button.IsChecked == true).Tag);
            Select(row, ToolbarVisibility.Overflow);
        }
        Assert.Equal(original.Count(item => item.Visibility != ToolbarVisibility.Overflow), changes);
        Assert.All(settings.Toolbar, item => Assert.Equal(ToolbarVisibility.Overflow, item.Visibility));
        Assert.Equal(settings.DefaultToolbar, original);
        Assert.NotSame(original, settings.Toolbar);
        Assert.True(view.ResetShortcuts.IsEnabled);
    });

    [Fact]
    public Task OpenActionsRemainsAvailableWhenEveryShortcutIsInOverflow() => host.RunAsync(() =>
    {
        AppSettings settings = new();
        settings.Toolbar = [.. settings.Toolbar.Select(item => item with { Visibility = ToolbarVisibility.Overflow })];
        ToolbarItem[] original = settings.Toolbar;
        ToolbarSettingsView view = new();
        view.Open(settings);
        Arrange(view, 184);
        Button open = view.OpenActions;
        Assert.True(open.IsEnabled);
        Assert.True(open.IsHitTestVisible);
        Assert.True(open.ActualWidth > 0 && open.ActualHeight > 0);
        Assert.True(open.TranslatePoint(new Point(open.ActualWidth, 0), view).X <= view.ActualWidth);
        int clicks = 0;
        open.Click += (_, _) => clicks++;
        Click(open);
        Assert.Equal(1, clicks);
        Assert.Same(original, settings.Toolbar);
    });

    [Fact]
    public Task ReorderingPreservesVisibilityAndResetRestoresOnlyTheActiveToolbar() => host.RunAsync(() =>
    {
        AppSettings settings = new();
        settings.SwitchPreset("主播");
        settings.ShowMessagePins = false;
        ToolbarItem[] original = settings.Toolbar;
        ToolbarSettingsView view = new();
        int changes = 0;
        view.Changed += () => changes++;
        view.Open(settings);
        Assert.False(Up(Row(view, 0)).IsEnabled);
        Assert.False(Down(Row(view, original.Length - 1)).IsEnabled);
        Grid first = Row(view, 0);
        Assert.True(Down(first).IsEnabled);
        Select(first, ToolbarVisibility.OnHover);
        Click(Down(first));
        Assert.Equal(original[0].Action, settings.Toolbar[1].Action);
        Assert.Equal(ToolbarVisibility.OnHover, settings.Toolbar[1].Visibility);
        Assert.Equal(original[0].Label, Label(Row(view, 1)).Text);
        Assert.Equal(ToolbarVisibility.OnHover, Assert.Single(Choices(Row(view, 1)), button =>
            button.IsChecked == true).Tag);
        Click(Up(Row(view, 1)));
        Assert.Equal(original[0].Label, Label(Row(view, 0)).Text);
        Assert.Equal(ToolbarVisibility.OnHover, settings.Toolbar[0].Visibility);
        Assert.Equal(3, changes);
        Assert.Equal("主播", settings.CurrentPreset);
        Click(view.ResetShortcuts);
        Assert.Equal(original, settings.Toolbar);
        Assert.Equal("主播", settings.CurrentPreset);
        Assert.True(settings.ShowComposer);
        Assert.False(settings.ShowMessagePins);
        Assert.Equal(2, settings.ChatLayout.Columns);
        Assert.False(view.ResetShortcuts.IsEnabled);
        Assert.Equal(4, changes);
    });

    [Fact]
    public Task ResizingDuringDragCancelsTheDropAndReusesTheRows() => host.RunAsync(() =>
    {
        AppSettings settings = new();
        ToolbarItem[] original = settings.Toolbar;
        ToolbarSettingsView view = new();
        view.Open(settings);
        Arrange(view, 340);
        ToolbarSettingRow first = Assert.IsType<ToolbarSettingRow>(Row(view, 0));
        Thumb grip = first.DragHandle;
        double distance = first.ActualHeight * 2;
        grip.RaiseEvent(new DragStartedEventArgs(5, 9) { RoutedEvent = Thumb.DragStartedEvent });
        grip.RaiseEvent(new DragDeltaEventArgs(0, distance) { RoutedEvent = Thumb.DragDeltaEvent });
        Assert.NotNull(Row(view, 2).Background);

        Arrange(view, 250);
        grip.RaiseEvent(new DragCompletedEventArgs(0, distance, false) { RoutedEvent = Thumb.DragCompletedEvent });

        Assert.Same(original, settings.Toolbar);
        Assert.Null(Row(view, 2).Background);
        Assert.Same(first, Row(view, 0));
        Assert.Equal(1, Grid.GetRow(first.Modes));

        Arrange(view, 340);
        Assert.Equal(0, Grid.GetRow(first.Modes));
        Click(first.MoveDown);
        Assert.Same(first, Row(view, 0));
        Assert.Equal(original[1].Label, first.Label.Text);
    });

    [Theory]
    [InlineData(184)]
    [InlineData(290)]
    [InlineData(300)]
    public Task NarrowAndWideRowsFitAndDragCommitsOnlyOnDrop(int width) => host.RunAsync(() =>
    {
        AppSettings settings = new();
        ToolbarItem[] original = settings.Toolbar;
        ToolbarSettingsView view = new()
        { FontSize = 13 };
        view.Open(settings);
        Arrange(view, width);
        foreach (Grid row in view.ShortcutRows.Children)
        {
            TextBlock label = Label(row);
            Assert.True(label.ActualWidth > 0);
            Assert.True(label.TranslatePoint(new Point(label.ActualWidth, 0), row)
                .X <= Up(row).TranslatePoint(default, row).X);
            foreach (ButtonBase? button in Choices(row).Cast<ButtonBase>().Append(Up(row)).Append(Down(row)))
            {
                Assert.True(button.ActualWidth >= 24);
                Assert.True(button.TranslatePoint(new Point(button.ActualWidth, 0), view).X <= width);
            }
        }
        int changes = 0;
        view.Changed += () => changes++;
        Grid first = Row(view, 0);
        Thumb grip = (Thumb)first.Children[0];
        double distance = first.ActualHeight * 2;
        ReadOnlySpan<bool> cancellationCases = [true, false];
        foreach (bool cancel in cancellationCases)
        {
            grip.RaiseEvent(new DragStartedEventArgs(5, 9) { RoutedEvent = Thumb.DragStartedEvent });
            grip.RaiseEvent(new DragDeltaEventArgs(0, distance) { RoutedEvent = Thumb.DragDeltaEvent });
            Assert.Same(original, settings.Toolbar);
            grip.RaiseEvent(new DragCompletedEventArgs(0, distance, cancel) { RoutedEvent = Thumb.DragCompletedEvent });
        }
        Assert.Equal(1, changes);
        Assert.Equal(original[0], settings.Toolbar[2]);
        Assert.Equal(original[1], settings.Toolbar[0]);
        Assert.Equal(original[2], settings.Toolbar[1]);
    });
}
