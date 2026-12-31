using System.Windows.Threading;
using DanmakuLite.Controls;
using DanmakuLite.Models;
using DanmakuLite.Services.Diagnostics;
using DanmakuLite.Services.Images;
using DanmakuLite.Views.Diagnostics;

namespace DanmakuLite.Shell;

internal sealed class PerformanceHost : IDisposable
{
    private readonly MainWindow _owner;
    private readonly PerformanceMonitor _monitor;
    private readonly AppSettings _settings;
    private bool _listening;
    private TimeSpan _lastFrame = TimeSpan.MinValue;

    internal PerformanceHost(MainWindow owner, string dataFolder, AppSettings settings)
    {
        _owner = owner;
        _settings = settings;
        _monitor = new PerformanceMonitor(owner.Chat.Counters, static () => CdnThumbnail.CachedBytes,
            action => owner.Dispatcher.BeginInvoke(DispatcherPriority.Background, action), dataFolder, CdnImages.Disk);
        _monitor.Frames.Changed += SetFrames;
        _monitor.Failed += owner.Toast;
    }

    internal PerformanceWindow? Window { get; private set; }

    internal void Open()
    {
        if (Window == null)
        {
            Window = new PerformanceWindow(_monitor, _settings, _owner.ScheduleSave) { Owner = _owner };
            Window.Closed += (_, _) => Window = null;
        }
        if (!Window.IsVisible)
        {
            Window.Show();
        }
        if (Window.WindowState == WindowState.Minimized)
        {
            Window.WindowState = WindowState.Normal;
        }
        Window.Activate();
    }

    internal void VisibilityChanged()
    {
        if (_owner.ClosingDown)
        {
            return;
        }
        if (_owner.IsVisible && Window is { IsVisible: false })
        {
            Window.Show();
        }
        else if (!_owner.IsVisible && Window is { IsVisible: true })
        {
            Window.Hide();
        }
        SetFrames(_monitor.Frames.Active);
    }

    private void SetFrames(bool sampling)
    {
        bool active = sampling && _owner.IsVisible && _owner.WindowState != WindowState.Minimized;
        if (_listening == active)
        {
            return;
        }
        _listening = active;
        if (active)
        {
            CompositionTarget.Rendering += Frame;
        }
        else
        {
            CompositionTarget.Rendering -= Frame;
        }
    }

    private void Frame(object? sender, EventArgs args)
    {
        if (args is RenderingEventArgs frame && _lastFrame != frame.RenderingTime)
        {
            _lastFrame = frame.RenderingTime;
            _monitor.Frame();
        }
    }

    public void Dispose()
    {
        Window?.Close();
        _monitor.Dispose();
    }
}
