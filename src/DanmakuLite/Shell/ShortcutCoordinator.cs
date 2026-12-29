using System.Windows.Threading;
using DanmakuLite.Models;
using DanmakuLite.Models.Settings;
using DanmakuLite.Views;
using DanmakuLite.Views.Toolbar;

namespace DanmakuLite.Shell;

// 标题栏、右键菜单和设置页共用操作及状态。窗口和快捷栏具有相同的生命周期。
internal sealed class ShortcutCoordinator
{
    private readonly MainWindow _window;
    private readonly AppSettings _settings;
    private readonly CaptionSetup _captions;
    private readonly UpdateCoordinator _updates;

    private ShortcutBar Bar => _window.HeaderActions;
    private ChatView Chat => _window.Chat;
    private bool HasRoom => _window.Session != null;
    private bool CanMarkCurrent => HasRoom && !Chat.Workspace.IsSplit && Chat.CanMarkCurrentRead;
    private bool CanMarkAll => HasRoom && Chat.TotalUnread > 0;

    internal ShortcutCoordinator(
        MainWindow window,
        AppSettings settings,
        CaptionSetup captions,
        UpdateCoordinator updates)
    {
        _window = window;
        _settings = settings;
        _captions = captions;
        _updates = updates;

        window.Header.ContextMenu = Bar.Menu;
        Button menuButton = window.Settings.Shortcuts.OpenActions;
        menuButton.Click += (_, _) => Bar.OpenMenu(menuButton);
        Bar.ActionRequested += Execute;
        Chat.SplitChanged += Refresh;
        Chat.ReadActionChanged += UpdateRead;
        Chat.PauseChanged += UpdatePause;
        updates.VersionChanged += Refresh;
    }

    internal void Arrange() => Bar.Configure(
        _settings.Toolbar,
        _window.Page,
        _window.Width,
        Chat.Workspace.IsSplit);

    internal void UpdateCaptions(string label) =>
        SetAction(ToolbarAction.Captions, label, _captions.Speech.Listening);

    private void UpdatePause() =>
        SetAction(ToolbarAction.Pause, Chat.Paused ? "继续滚动" : "暂停滚动", Chat.Paused, HasRoom);

    private void UpdateRead()
    {
        SetAction(ToolbarAction.MarkCurrentRead, "当前标签全部已读", enabled: CanMarkCurrent);
        SetAction(ToolbarAction.MarkRead, ToolbarItem.MarkReadLabel(Chat.TotalUnread), enabled: CanMarkAll);
    }

    private void SetAction(ToolbarAction action, string label, bool active = false, bool enabled = true) =>
        Bar.UpdateAction(action, enabled, label, active);

    internal void Refresh()
    {
        bool canFilter = _settings.CanFilterUnread;
        bool filtering = canFilter && _settings.OnlyUnread;
        SetAction(ToolbarAction.Pin, _settings.OnTop ? "取消置顶" : "窗口置顶", _settings.OnTop);
        SetAction(ToolbarAction.Mini, HasRoom ? "迷你模式 · 按 Esc 还原" : "进入直播间后可使用迷你模式", enabled: HasRoom);
        SetAction(ToolbarAction.Composer, _settings.ShowComposer ? "收起发送框" : "展开发送框", _settings.ShowComposer);
        UpdatePause();
        SetAction(ToolbarAction.OnlyUnread, filtering ? "退出仅看未读" : "仅看未读", filtering, canFilter);
        UpdateRead();
        SetAction(ToolbarAction.AddPanel, Chat.Workspace.IsSplit ? "添加面板" : "添加标签", enabled: HasRoom);
        SetAction(ToolbarAction.Presets, $"切换到{_settings.AlternatePreset}模式");
        SetAction(ToolbarAction.Settings, _updates.Version == null ? "设置" : $"设置 · 可更新至 v{_updates.Version}");
        SetAction(ToolbarAction.Hide, "隐藏到托盘");
        SetAction(ToolbarAction.Exit, "退出浮幕");
        Arrange();
    }

    internal void Execute(ToolbarAction action)
    {
        if (_window.ClosingDown)
        {
            return;
        }

        switch (action)
        {
            case ToolbarAction.Pin:
                ToggleOnTop();
                break;
            case ToolbarAction.Mini when HasRoom:
                _window.Navigate(Screen.Chat, inputOnly: true);
                break;
            case ToolbarAction.Captions:
                _captions.Toggle();
                break;
            case ToolbarAction.Composer:
                Chat.ToggleComposer();
                break;
            case ToolbarAction.Pause when HasRoom:
                Chat.TogglePause();
                break;
            case ToolbarAction.OnlyUnread:
                Chat.ToggleUnreadFilter();
                break;
            case ToolbarAction.MarkRead when CanMarkAll:
                Chat.MarkAllRead();
                break;
            case ToolbarAction.MarkCurrentRead when CanMarkCurrent:
                Chat.MarkCurrentRead();
                break;
            case ToolbarAction.AddPanel:
                OpenPanelMenu();
                break;
            case ToolbarAction.Presets:
                SwitchPreset();
                break;
            case ToolbarAction.Settings:
                if (_window.Page == Screen.Settings)
                {
                    _window.Settings.ScrollToTop();
                }
                else
                {
                    _window.Navigate(Screen.Settings);
                }

                break;
            case ToolbarAction.Hide:
                _window.ToggleWindow();
                break;
            case ToolbarAction.Exit:
                _window.Exit();
                break;
        }
    }

    private void ToggleOnTop()
    {
        _settings.OnTop = !_settings.OnTop;
        if (_window.Page == Screen.Settings)
        {
            _window.Settings.OnTop.IsChecked = _settings.OnTop;
        }

        _window.ApplySettings();
    }

    private void SwitchPreset()
    {
        _settings.SwitchPreset(_settings.AlternatePreset);
        if (_window.Page == Screen.Settings)
        {
            _window.Settings.LoadPreset(_settings);
        }

        _window.ApplySettings();
        Chat.Tabs.SelectAll();
        _window.Toast($"已切换到{_settings.CurrentPreset}模式");
    }

    private void OpenPanelMenu()
    {
        if (_window.Session is not { } session)
        {
            return;
        }

        if (_window.Page != Screen.Chat || _window.InputOnly)
        {
            _window.Navigate(Screen.Chat);
        }

        // 恢复窗口并完成布局后再计算分栏选项，切房或进入迷你模式时丢弃旧请求。
        _window.Dispatcher.InvokeAsync(() =>
        {
            if (_window.ClosingDown || !_window.IsVisible || _window.Page != Screen.Chat)
            {
                return;
            }

            if (_window.Session != session || _window.InputOnly)
            {
                return;
            }

            Bar.OpenPanelMenu(Chat.Workspace);
        }, DispatcherPriority.Loaded);
    }
}
