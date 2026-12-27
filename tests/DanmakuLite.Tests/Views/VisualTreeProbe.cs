using System.Windows;
using System.Windows.Media;

namespace DanmakuLite.Tests.Views;

internal static class VisualTreeProbe
{
    internal static T? Find<T>(DependencyObject root) where T : DependencyObject
    {
        if (root is T result)
        {
            return result;
        }
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            if (Find<T>(VisualTreeHelper.GetChild(root, i)) is { } child)
            {
                return child;
            }
        }
        return null;
    }
}
