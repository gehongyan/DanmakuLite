using DanmakuLite.Desktop.Views.Diagnostics;
using DanmakuLite.Services.Diagnostics;
using DanmakuLite.Services.Images;

namespace DanmakuLite.Desktop.Shell;

internal sealed class PerformanceHost : IDisposable
{
    private readonly DesktopShell _shell;
    private readonly PerformanceMonitor _monitor;
    private readonly Action<TimeSpan> _frame;
    private bool _requested;
    private bool _disposed;

    internal PerformanceHost(DesktopShell shell)
    {
        _shell = shell;
        _frame = Frame;
        ClientContext context = shell.Context;
        _monitor = new PerformanceMonitor(shell.Timeline.Feed.Counters, () => context.Images.Bytes,
            action => Dispatcher.UIThread.Post(action, DispatcherPriority.Background),
            context.Store?.DataFolder, context.Demo ? null : CdnImages.Disk);
        _monitor.Frames.Changed += active =>
        {
            if (active)
            {
                RequestFrame();
            }
        };
        _monitor.Failed += shell.Toast;
    }

    internal PerformanceWindow? Window { get; private set; }

    internal void Open()
    {
        if (_disposed)
        {
            return;
        }
        if (_shell.Page == Screen.Settings)
        {
            _shell.Back();
        }
        if (Window == null)
        {
            Window = new PerformanceWindow(_monitor, _shell.Settings, _shell.ScheduleSave);
            Window.Closed += (_, _) => Window = null;
            var screen = _shell.Window.Screens.ScreenFromWindow(_shell.Window) ?? _shell.Window.Screens.Primary;
            if (screen != null)
            {
                Window.Width = Math.Min(Window.Width, screen.WorkingArea.Width / screen.Scaling);
                Window.Height = Math.Min(Window.Height, screen.WorkingArea.Height / screen.Scaling);
            }
        }
        if (!Window.IsVisible)
        {
            Window.Show(_shell.Window);
        }
        if (Window.WindowState == WindowState.Minimized)
        {
            Window.WindowState = WindowState.Normal;
        }
        Window.Activate();
    }

    internal void VisibilityChanged()
    {
        if (_disposed)
        {
            return;
        }

        if (_shell.IsVisible && Window is { IsVisible: false })
        {
            Window.Show(_shell.Window);
        }
        else if (!_shell.IsVisible && Window is { IsVisible: true })
        {
            Window.Hide();
        }
        RequestFrame();
    }

    private void RequestFrame()
    {
        if (!_requested && !_disposed && _monitor.Frames.Active && _shell.IsVisible)
        {
            _requested = true;
            _shell.Window.RequestAnimationFrame(_frame);
        }
    }

    private void Frame(TimeSpan elapsed)
    {
        _requested = false;
        if (!_disposed && _monitor.Frames.Active && _shell.IsVisible)
        {
            _monitor.Frame();
            RequestFrame();
        }
    }

    public void Dispose()
    {
        _disposed = true;
        Window?.Close();
        _monitor.Dispose();
    }
}
