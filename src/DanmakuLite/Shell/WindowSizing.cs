using DanmakuLite.Interop;
using DanmakuLite.Models;
using DanmakuLite.Models.Layout;

namespace DanmakuLite.Shell;

// 只有用户拖动正常聊天窗口才改变偏好尺寸。设置、扫码、迷你模式和字幕都临时借用同一个窗口。
internal sealed class WindowSizing(Window window, AppSettings settings)
{
    private SettingsWindowPlacement? _origin;
    private readonly MiniCaptionLayout _mini = new();
    private int _arrangements;

    internal bool Adjusting => _arrangements > 0;
    internal bool HasOrigin => _origin != null;
    internal bool FromStrip => _origin?.StripWidth != null;

    internal bool IsTemporary(Screen page) => HasOrigin && page is Screen.Settings or Screen.Login;

    internal bool CaptureForSettings(bool strip)
    {
        if (_origin != null)
        {
            return false;
        }

        _origin = SettingsWindowPlacement.Capture(window, strip);
        return true;
    }

    internal void RestoreOrigin()
    {
        // 先让字幕和迷你模式确定实际高度，避免靠近下边缘时按普通窗口高度收回。
        _origin?.Restore(window);
        _origin = null;
    }

    internal void Reset()
    {
        _origin = null;
        settings.Width = SettingsWindowPlacement.Default.Width;
        settings.Height = SettingsWindowPlacement.Default.Height;
        settings.CaptionHistoryHeight = 0;
        settings.MiniCaptionHistoryHeight = 0;
    }

    internal void SizeForPage(Screen page, bool strip)
    {
        _arrangements++;
        try
        {
            window.MinWidth = page == Screen.Settings ? 320 : 240;
            if (strip)
            {
                window.Width = _origin?.StripWidth ?? settings.Width;
                return;
            }

            _mini.Configure(0, 0);
            window.MaxHeight = double.PositiveInfinity;
            if (IsTemporary(page))
            {
                // 先解除迷你模式、展开字幕的高度约束，再一次性移动并调整大小。
                window.MinHeight = 0;
                SettingsWindowPlacement.Center(window, page == Screen.Settings
                    ? SettingsWindowPlacement.Preferred : SettingsWindowPlacement.Default);
                window.MinHeight = 160;
                return;
            }

            window.MinHeight = 160;
            window.Width = page == Screen.Chat ? settings.Width : SettingsWindowPlacement.Default.Width;
            window.Height = page == Screen.Chat ? settings.Height : SettingsWindowPlacement.Default.Height;
        }
        finally
        {
            _arrangements--;
        }
    }

    internal void ResizeForCaptions(double minimum)
    {
        if (window.MinHeight.Equals(minimum))
        {
            return;
        }

        SetHeight(minimum, Math.Max(minimum, settings.Height), double.PositiveInfinity);
    }

    internal double ResizeStrip(double height, bool expanded = false)
    {
        bool changed = _mini.Configure(expanded ? height : 0, settings.MiniCaptionHistoryHeight);
        if (expanded)
        {
            if (changed)
            {
                SetHeight(_mini.MinimumWindowHeight, _mini.WindowHeight, double.PositiveInfinity);
            }
            return _mini.HistoryHeight;
        }

        if (window.Height.Equals(height) && window.MinHeight.Equals(height) && window.MaxHeight.Equals(height))
        {
            return 0;
        }

        SetHeight(height, height, height);
        return 0;
    }

    internal bool ResizeMiniHistory(double windowHeight, bool userResize)
    {
        if (!_mini.Resize(windowHeight))
        {
            return false;
        }
        if (userResize)
        {
            settings.MiniCaptionHistoryHeight = _mini.HistoryHeight;
        }
        return true;
    }

    private void SetHeight(double minimum, double height, double maximum)
    {
        _arrangements++;
        try
        {
            // 缩小时先解除旧的最小高度，放大时先解除旧的最大高度。
            if (minimum < window.MinHeight)
            {
                window.MinHeight = minimum;
            }

            window.MaxHeight = maximum;
            window.Height = height;
            window.MinHeight = minimum;
        }
        finally
        {
            _arrangements--;
        }
    }

    internal void RememberResize(double? width, double? height)
    {
        if (width.HasValue)
        {
            settings.Width = width.Value;
        }

        // 最小高度可能由字幕临时撑高。拖到受限位置时保留用户原来的小窗口高度。
        if (height.HasValue && (height.Value > window.MinHeight || settings.Height >= window.MinHeight))
        {
            settings.Height = height.Value;
        }
    }
}
