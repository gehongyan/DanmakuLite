using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using DanmakuLite.Views.Toolbar;

namespace DanmakuLite.Views;

internal static class WindowDrag
{
    internal static bool CanStart(DependencyObject root, DependencyObject? source)
    {
        // 弹幕中的 Run 走内容树，按钮模板等走可视树。只接受来自当前窗口的按下事件。
        for (DependencyObject? node = source; node != null; node = Parent(node))
        {
            if (node is ButtonBase or TextBoxBase or PasswordBox or Hyperlink or Thumb or ScrollBar
                or Slider or MenuBase or Popup or ShortcutBar or (Selector and not ListBox))
            {
                return false;
            }

            if (node == root)
            {
                return true;
            }
        }
        return false;
    }

    private static DependencyObject? Parent(DependencyObject node) => node switch
    {
        ContentElement content => ContentOperations.GetParent(content) ?? (content as FrameworkContentElement)?.Parent,
        Visual visual => VisualTreeHelper.GetParent(visual),
        _ => null
    };
}
