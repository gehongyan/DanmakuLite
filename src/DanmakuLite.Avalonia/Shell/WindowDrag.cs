using Avalonia.Controls.Primitives;
using Avalonia.VisualTree;

namespace DanmakuLite.Desktop.Shell;

internal static class WindowDrag
{
    internal static bool CanStart(Visual root, Visual? source, PointerType pointer)
    {
        // 鼠标可从列表和正文拖窗，触摸屏和笔仍可在内容区滚动。
        bool movable = pointer == PointerType.Mouse;
        for (Visual? node = source; node != null; node = node.GetVisualParent())
        {
            if (node is Button or TextBox or SelectableTextBlock or Thumb or ScrollBar or Slider
                or MenuBase or Popup or ShortcutStrip or (SelectingItemsControl and not ListBox)
                || node is Border border && border.Classes.Contains("grip"))
            {
                return false;
            }

            movable |= node is WindowHeader;
            if (node == root)
            {
                return movable;
            }
        }
        return false;
    }
}
