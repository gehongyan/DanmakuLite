using System.Windows.Threading;
using DanmakuLite.Models;
using DanmakuLite.Updates;

namespace DanmakuLite.Shell;

internal sealed class UpdateCoordinator : IDisposable
{
    private readonly MainWindow _window;
    private readonly AppSettings _settings;
    private UpdateSession? _session;
    private readonly UpdateClient _client = new();
    private readonly UpdateWorkflow _workflow;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromHours(6) };

    internal event Action? VersionChanged;
    internal Version? Version => _workflow.Version;

    internal UpdateCoordinator(MainWindow window, AppSettings settings)
    {
        _window = window;
        _settings = settings;
        _workflow = new UpdateWorkflow(_client.CheckAsync, _client.PrepareAsync, Install, ConfirmAsync);
        _workflow.Changed += Render;
        _timer.Tick += CheckOnTimer;
        window.Rooms.UpdateRequested += OpenAvailableUpdate;
        window.Settings.UpdateRequested += RequestUpdate;
        window.Settings.ChannelRequested += SwitchChannel;
    }

    internal void Start()
    {
        _session = new UpdateSession(() => _window.Dispatcher.InvokeAsync(_window.Exit));
        _window.ContentRendered += FirstRender;
        _timer.Start();
        Run(manual: false);
    }

    private void FirstRender(object? sender, EventArgs e)
    {
        _window.ContentRendered -= FirstRender;
        if (!_window.ClosingDown)
        {
            UpdateSession.WindowReady(_window.Toast);
            InstalledPackageCleanup.Schedule(_window.Lifetime);
        }
    }

    private void CheckOnTimer(object? sender, EventArgs e) => Run(manual: false);

    private void OpenAvailableUpdate()
    {
        if (_workflow.Busy || Version == null)
        {
            return;
        }

        _window.Navigate(Screen.Settings);
        RequestUpdate();
    }

    private void RequestUpdate() => Run(manual: true);

    private void SwitchChannel(UpdateChannel channel) => Run(true, channel);

    private async void Run(bool manual, UpdateChannel? switchTo = null)
    {
        if (_window.ClosingDown)
        {
            return;
        }

        await _workflow.RunAsync(manual, _settings.CheckForUpdates, _window.Lifetime, switchTo);
    }

    private Task<bool> ConfirmAsync(string prompt)
    {
        if (_window.ClosingDown || !_window.IsVisible || _window.Page != Screen.Settings)
        {
            return Task.FromResult(false);
        }
        if (_window.BusyForUpdate)
        {
            throw new InvalidOperationException("请等待发送或安装完成后再更新");
        }

        MessageBoxResult answer = MessageBox.Show(
            _window, prompt, "更新浮幕", MessageBoxButton.OKCancel, MessageBoxImage.Information, MessageBoxResult.Cancel);
        return Task.FromResult(answer == MessageBoxResult.OK && !_window.ClosingDown);
    }

    private string? Install(PreparedUpdate prepared, UpdateRelease update, bool switching)
    {
        if (_window.ClosingDown || !_window.IsVisible || _window.Page != Screen.Settings)
        {
            return null;
        }
        if (_window.BusyForUpdate)
        {
            return "请等待发送或安装完成后再更新";
        }
        prepared.Launch(update, switching);
        _window.Exit();
        return null;
    }

    private void Render()
    {
        if (_window.ClosingDown)
        {
            return;
        }

        _window.Rooms.ShowUpdate(Version, _workflow.Busy);
        if (_workflow.Busy)
        {
            _window.Settings.ShowUpdate(_workflow.Button, _workflow.Status, busy: true);
            return;
        }

        _window.HeaderActions.SetUpdate(Version != null);
        VersionChanged?.Invoke();
        _window.Settings.ShowUpdate(_workflow.Button, _workflow.Status);
    }

    public void Dispose()
    {
        _window.ContentRendered -= FirstRender;
        _timer.Stop();
        _timer.Tick -= CheckOnTimer;
        _window.Rooms.UpdateRequested -= OpenAvailableUpdate;
        _window.Settings.UpdateRequested -= RequestUpdate;
        _window.Settings.ChannelRequested -= SwitchChannel;
        _workflow.Changed -= Render;
        _session?.Dispose();
        _client.Dispose();
    }
}
