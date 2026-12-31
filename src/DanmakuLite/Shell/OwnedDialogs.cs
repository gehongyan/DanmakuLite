using DanmakuLite.Views.Diagnostics;
using DanmakuLite.Views.Workspace;

namespace DanmakuLite.Shell;

internal static class OwnedDialogs
{
    internal static void Close(Window owner)
    {
        // 浮窗的 Close 会把面板停靠回主窗口。老板键只关闭对话框，浮窗由工作台统一隐藏。
        foreach (Window dialog in Enumerate(owner).ToArray())
        {
            dialog.Close();
        }
    }

    internal static void Activate(Window owner) =>
        Enumerate(owner).FirstOrDefault(dialog => dialog.IsVisible)?.Activate();

    private static IEnumerable<Window> Enumerate(Window owner) =>
        owner.OwnedWindows.OfType<Window>().Where(window => window is not (FloatingFeedWindow or PerformanceWindow));
}
