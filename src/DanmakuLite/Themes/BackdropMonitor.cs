using System.Windows.Interop;
using System.Windows.Threading;
using DanmakuLite.Interop;

namespace DanmakuLite.Themes;

internal sealed class BackdropMonitor
{
    private readonly MainWindow _window;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly BackdropThemeSelector _selector = new();
    private bool _sampling;
    private int _generation;

    internal BackdropMonitor(MainWindow window)
    {
        _window = window;
        _timer.Tick += (_, _) => Refresh();
    }

    internal bool IsLight => _selector.IsLight;
    internal event Action? Changed;

    internal void SetActive(bool enabled)
    {
        if (enabled == _timer.IsEnabled)
        {
            return;
        }

        _generation++;
        _timer.IsEnabled = enabled;
        if (enabled)
        {
            Refresh();
        }
        else
        {
            _selector.Update([]);
        }
    }

    private async void Refresh()
    {
        if (_sampling || !_timer.IsEnabled || !_window.IsVisible || _window.WindowState == WindowState.Minimized)
        {
            return;
        }

        nint hwnd = new WindowInteropHelper(_window).Handle;
        if (hwnd == 0 || NativeMethods.GetWindowRect(hwnd, out WindowRect bounds) == 0)
        {
            return;
        }

        if (!_window.IsLoaded || !_window.IsArrangeValid || _window.Frame.Background is not SolidColorBrush brush)
        {
            return;
        }

        Color fill = brush.Color;
        Point[] points = fill.A < BackdropSampler.MaxFillAlpha ? BackdropPoints.ForWindow(_window) : [];
        int generation = _generation;
        _sampling = true;
        try
        {
            byte[] samples = await Task.Run(() => BackdropSampler.Sample(bounds, fill, points));
            if (generation != _generation || !_timer.IsEnabled ||
                _window.Frame.Background is not SolidColorBrush current || current.Color != fill ||
                NativeMethods.GetWindowRect(hwnd, out WindowRect now) == 0 || !bounds.Equals(now))
            {
                return;
            }

            if (_selector.Update(samples))
            {
                Changed?.Invoke();
            }
        }
        finally
        {
            _sampling = false;
        }
    }
}
