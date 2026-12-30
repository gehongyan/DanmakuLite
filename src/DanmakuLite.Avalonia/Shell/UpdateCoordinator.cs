using DanmakuLite.Updates;

namespace DanmakuLite.Desktop.Shell;

internal sealed class UpdateCoordinator : IDisposable
{
    private readonly DesktopShell _shell;
    private UpdateSession? _session;
    private readonly UpdateClient _client = new();
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromHours(6) };

    internal UpdateWorkflow Workflow { get; }

    internal UpdateCoordinator(DesktopShell shell)
    {
        _shell = shell;
        Workflow = new UpdateWorkflow(_client.CheckAsync, _client.PrepareAsync, Install, ConfirmAsync,
            initialSource: shell.Settings.UpdateSource);
        Workflow.SourceChanged += SaveSource;
        Workflow.BackgroundCheckFailed += NotifyFailure;
        Workflow.Changed += Render;
        _shell.Picker.UpdateRequested += OpenUpdate;
        _timer.Tick += CheckOnTimer;
    }

    internal void Start()
    {
        _session = new UpdateSession(() => Dispatcher.UIThread.Post(_shell.Window.Close));
        Dispatcher.UIThread.Post(() =>
        {
            if (!_shell.ClosingDown)
            {
                UpdateSession.WindowReady(_shell.Window.Toast);
                InstalledPackageCleanup.Schedule(_shell.Lifetime);
            }
        }, DispatcherPriority.Background);
        _timer.Start();
        _ = RunAsync(false);
    }

    private void OpenUpdate()
    {
        if (!Workflow.Busy && Workflow.Version != null)
        {
            _shell.Navigate(Screen.Settings);
            _ = RunAsync(true);
        }
    }

    private void CheckOnTimer(object? sender, EventArgs args) => _ = RunAsync(false);

    internal Task RunAsync(bool manual, UpdateChannel? switchTo = null) =>
        Workflow.RunAsync(manual, _shell.Settings.CheckForUpdates, _shell.Lifetime, switchTo);

    private void SaveSource(UpdateSource source)
    {
        _shell.Settings.UpdateSource = source;
        _shell.ScheduleSave();
    }

    private void NotifyFailure(string message)
    {
        if (!_shell.ClosingDown && _shell.IsVisible && _shell.Page != Screen.Settings)
        {
            _shell.Toast(message);
        }
    }

    private void Render()
    {
        if (!_shell.ClosingDown)
        {
            _shell.Picker.ShowUpdate(Workflow.Version, Workflow.Busy);
        }
    }

    private async Task<bool> ConfirmAsync(string prompt)
    {
        if (_shell.ClosingDown || !_shell.IsVisible || _shell.Page != Screen.Settings)
        {
            return false;
        }
        if (_shell.BusyForUpdate)
        {
            throw new InvalidOperationException("请等待发送或安装完成后再更新");
        }

        return await Sheet.Ask(_shell.Window, "更新浮幕", prompt, "下载并重启");
    }

    private string? Install(PreparedUpdate prepared, UpdateRelease update, bool switching)
    {
        if (_shell.ClosingDown || !_shell.IsVisible || _shell.Page != Screen.Settings)
        {
            return null;
        }
        if (_shell.BusyForUpdate)
        {
            return "请等待发送或安装完成后再更新";
        }
        prepared.Launch(update, switching);
        _shell.Window.Close();
        return null;
    }

    public void Dispose()
    {
        _timer.Stop();
        _timer.Tick -= CheckOnTimer;
        _shell.Picker.UpdateRequested -= OpenUpdate;
        Workflow.SourceChanged -= SaveSource;
        Workflow.BackgroundCheckFailed -= NotifyFailure;
        Workflow.Changed -= Render;
        _session?.Dispose();
        _client.Dispose();
    }
}
