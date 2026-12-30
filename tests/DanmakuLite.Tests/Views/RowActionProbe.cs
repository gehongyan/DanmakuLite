using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using DanmakuLite.Views.Messages;

namespace DanmakuLite.Tests.Views;

internal static class RowActionProbe
{
    internal static RowActions Layer(Button button) =>
        Assert.IsType<RowActions>(VisualTreeHelper.GetParent(button));

    internal static void Hover(Button button, bool inside)
    {
        RowActions layer = Layer(button);
        Grid surface = Assert.IsType<Grid>(VisualTreeHelper.GetParent(layer));
        surface.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, 0)
        {
            RoutedEvent = inside ? Mouse.MouseEnterEvent : Mouse.MouseLeaveEvent
        });
    }

    internal static void AssertHidden(Button button)
    {
        RowActions layer = Layer(button);
        Assert.Equal(0, layer.Opacity);
        Assert.False(layer.IsHitTestVisible);
        Assert.False(button.IsHitTestVisible);
    }
}
