using System.Windows.Threading;
using DanmakuLite.Models;
using DanmakuLite.Updates;

namespace DanmakuLite.Shell;

internal sealed class UpdateCoordinator : IDisposable
{
    private readonly MainWindow _window;
    private readonly AppSettings _settings;
    private readonly UpdateClient _client = new();
    private readonly UpdateWorkflow _workflow;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromHours(6) };

    internal event Action? VersionChanged;
    internal Version? Version => _workflow.Version;

    internal UpdateCoordinator(MainWindow window, AppSettings settings)
    {
        _window = window;
        _settings = settings;
        _workflow = new UpdateWorkflow(_client.CheckAsync, _client.DownloadAsync, ConfirmInstall);
        _workflow.Changed += Render;
        _timer.Tick += CheckOnTimer;
        window.Rooms.UpdateRequested += OpenAvailableUpdate;
        window.Settings.UpdateRequested += RequestUpdate;
    }

    internal void Start()
    {
        _window.ContentRendered += FirstRender;
        _timer.Start();
        Run(manual: false);
    }

    private void FirstRender(object? sender, EventArgs e)
    {
        _window.ContentRendered -= FirstRender;
        if (!_window.ClosingDown)
        {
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

    private async void Run(bool manual)
    {
        if (_window.ClosingDown)
        {
            return;
        }

        await _workflow.RunAsync(manual, _settings.CheckForUpdates, _window.Lifetime);
    }

    private string? ConfirmInstall(string path, UpdateRelease update)
    {
        if (_window.ClosingDown || !_window.IsVisible || _window.Page != Screen.Settings)
        {
            return null;
        }

        if (_window.BusyForUpdate)
        {
            return "请等待发送或安装完成后再更新";
        }

        string prompt = $"安装浮幕 v{update.Version}？\n\n浮幕将退出，当前字幕和未发送的草稿会清空。登录、设置和模型会保留。";
        MessageBoxResult answer = MessageBox.Show(
            _window, prompt, "更新浮幕", MessageBoxButton.OKCancel, MessageBoxImage.Information, MessageBoxResult.Cancel);
        if (answer != MessageBoxResult.OK || _window.ClosingDown)
        {
            return null;
        }

        UpdateClient.Launch(path, update);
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
            _window.Settings.ShowUpdate(_workflow.Downloading ? "下载中…" : "检查中…", _workflow.Status, busy: true);
            return;
        }

        _window.HeaderActions.SetUpdate(Version != null);
        VersionChanged?.Invoke();
        _window.Settings.ShowUpdate(Version == null ? "检查更新" : $"更新至 {Version}", _workflow.Status);
    }

    public void Dispose()
    {
        _window.ContentRendered -= FirstRender;
        _timer.Stop();
        _timer.Tick -= CheckOnTimer;
        _window.Rooms.UpdateRequested -= OpenAvailableUpdate;
        _window.Settings.UpdateRequested -= RequestUpdate;
        _workflow.Changed -= Render;
        _client.Dispose();
    }
}
