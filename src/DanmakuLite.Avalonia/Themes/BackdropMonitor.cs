using DanmakuLite.Interop;
using DanmakuLite.Themes;
using Pixel = System.Drawing.Point;
using Tint = System.Drawing.Color;

namespace DanmakuLite.Desktop.Themes;

internal sealed class BackdropMonitor
{
    private readonly Window _window;
    private readonly Border _frame;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly BackdropThemeSelector _selector = new();
    private int _generation;
    private bool _sampling;

    internal BackdropMonitor(Window window, Border frame)
    {
        _window = window;
        _frame = frame;
        _timer.Tick += (_, _) => Refresh();
    }

    internal event Action? Changed;
    internal bool IsLight => _selector.IsLight;

    internal void SetActive(bool enabled)
    {
        if (enabled == _timer.IsEnabled)
        {
            return;
        }

        _generation++;
        _timer.IsEnabled = enabled;
        if (!enabled)
        {
            _selector.Update([]);
        }
        else
        {
            Refresh();
        }
    }

    private async void Refresh()
    {
        if (_sampling || !_timer.IsEnabled || !_window.IsVisible || _window.WindowState == WindowState.Minimized
            || _window.TryGetPlatformHandle() is not { HandleDescriptor: "HWND", Handle: var hwnd }
            || hwnd == 0 || NativeMethods.GetWindowRect(hwnd, out WindowRect bounds) == 0
            || _frame.Background is not ISolidColorBrush brush)
        {
            return;
        }

        Color color = brush.Color;
        Tint fill = Tint.FromArgb(color.A, color.R, color.G, color.B);
        int padding = (int)Math.Ceiling(3 * _window.RenderScaling);
        Pixel[] points = fill.A < BackdropSampler.MaxFillAlpha ? Gutter(bounds, padding) : [];
        int generation = _generation;
        _sampling = true;
        try
        {
            byte[] samples = await Task.Run(() => BackdropSampler.Sample(bounds, fill, points));
            if (generation == _generation && _timer.IsEnabled && _window.IsVisible
                && _frame.Background is ISolidColorBrush current && current.Color == color
                && NativeMethods.GetWindowRect(hwnd, out WindowRect now) != 0 && now == bounds
                && _selector.Update(samples))
            {
                Changed?.Invoke();
            }
        }
        finally
        {
            _sampling = false;
        }
    }

    // 只取边框内侧的空白。无需遍历列表，也不会触发布局。
    private static Pixel[] Gutter(WindowRect bounds, int padding)
    {
        Pixel[] result = new Pixel[12];
        for (int i = 0; i < 3; i++)
        {
            int x = bounds.Left + (bounds.Right - bounds.Left) * (i + 1) / 4;
            int y = bounds.Top + (bounds.Bottom - bounds.Top) * (i + 1) / 4;
            result[i * 4] = new Pixel(x, bounds.Top + padding);
            result[i * 4 + 1] = new Pixel(x, bounds.Bottom - padding - 1);
            result[i * 4 + 2] = new Pixel(bounds.Left + padding, y);
            result[i * 4 + 3] = new Pixel(bounds.Right - padding - 1, y);
        }
        return result;
    }
}
