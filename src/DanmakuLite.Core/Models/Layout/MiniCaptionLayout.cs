namespace DanmakuLite.Models.Layout;

// 迷你窗口的工具条、翻译标识和输入框占用固定空间。只有字幕历史随窗口高度变化。
internal sealed class MiniCaptionLayout
{
    internal const double ComposerHeight = 54;
    internal const double MinimumHeight = 44;

    private double _fixedHeight;

    internal bool Expanded => _fixedHeight > 0;
    internal double HistoryHeight { get; private set; }
    internal double WindowHeight => _fixedHeight + HistoryHeight;
    internal double MinimumWindowHeight => _fixedHeight + MinimumHeight;

    internal static double PreferredHeight(double preference) =>
        preference > 0 && double.IsFinite(preference) ? Math.Max(MinimumHeight, preference) : 144;

    internal bool Configure(double fixedHeight, double preference)
    {
        if (fixedHeight == _fixedHeight)
        {
            return false;
        }

        if (fixedHeight == 0)
        {
            HistoryHeight = 0;
        }
        else if (!Expanded)
        {
            HistoryHeight = PreferredHeight(preference);
        }
        _fixedHeight = fixedHeight;
        return true;
    }

    internal bool Resize(double windowHeight)
    {
        if (!Expanded || !double.IsFinite(windowHeight) || windowHeight < MinimumWindowHeight)
        {
            return false;
        }

        double height = windowHeight - _fixedHeight;
        if (Math.Abs(height - HistoryHeight) < 0.01)
        {
            return false;
        }
        HistoryHeight = height;
        return true;
    }
}
