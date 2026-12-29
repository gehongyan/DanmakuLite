using DanmakuLite.Desktop.Views.Feed;

namespace DanmakuLite.Desktop.Shell;

internal sealed class WindowCommands(DesktopShell shell)
{
    private AppSettings Settings => shell.Settings;
    private FeedController Feed => shell.Timeline.Feed;
    private bool InRoom => shell.Session != null;
    private FeedGroup Selection => shell.Timeline.Workspace.Choice;
    private FeedGroup Scope => Selection == FeedGroup.None ? FeedGroup.Messages : Selection;

    internal bool Available(ToolbarAction action) => action switch
    {
        ToolbarAction.Mini or ToolbarAction.Pause => InRoom,
        ToolbarAction.OnlyUnread => Feed.Subscriptions.CanFilterUnread,
        ToolbarAction.MarkRead => InRoom && Feed.Subscriptions.CanFilterUnread,
        ToolbarAction.MarkCurrentRead => InRoom && !shell.Timeline.Workspace.Split
            && (Feed.Subscriptions.Manual & Scope) != 0,
        _ => true
    };

    internal bool Enabled(ToolbarAction action) => action switch
    {
        ToolbarAction.MarkCurrentRead => Available(action) && Feed.Unread(Selection) > 0,
        ToolbarAction.MarkRead => Available(action) && Feed.TotalUnread > 0,
        _ => Available(action)
    };

    internal bool Active(ToolbarAction action) => action switch
    {
        ToolbarAction.Pin => Settings.OnTop,
        ToolbarAction.Mini => shell.Mini,
        ToolbarAction.Pause => Feed.Paused,
        ToolbarAction.Captions => shell.Speech.Listening || shell.Speech.Installing || shell.Captions.Preparing,
        ToolbarAction.Composer => Settings.ShowComposer,
        ToolbarAction.OnlyUnread => Feed.OnlyUnread,
        _ => false
    };

    internal static string Icon(ToolbarAction action) => action switch
    {
        ToolbarAction.Pin => "\uE718",
        ToolbarAction.Mini => "\uE765",
        ToolbarAction.Captions => "\uE7F0",
        ToolbarAction.Composer => "\uE70F",
        ToolbarAction.Pause => "\uE769",
        ToolbarAction.OnlyUnread => "\uE71C",
        ToolbarAction.MarkCurrentRead => "\uE73A",
        ToolbarAction.MarkRead => "\uE73E",
        ToolbarAction.AddPanel => "\uE710",
        ToolbarAction.Presets => "\uE8A9",
        ToolbarAction.Settings => "\uE713",
        ToolbarAction.Hide => "\uE711",
        ToolbarAction.Exit => "\uE7E8",
        _ => throw new ArgumentOutOfRangeException(nameof(action))
    };

    internal void Invoke(ToolbarAction action, Control anchor)
    {
        if (!Enabled(action) || shell.ClosingDown)
        {
            return;
        }

        switch (action)
        {
            case ToolbarAction.Pin:
                Settings.OnTop = !Settings.OnTop;
                shell.Window.ApplyTopmost();
                shell.Header.Refresh();
                shell.ScheduleSave();
                break;
            case ToolbarAction.Mini:
                shell.Show(Screen.Chat, !shell.Mini);
                break;
            case ToolbarAction.Captions:
                if (!InRoom && shell.Page != Screen.Settings)
                {
                    shell.Navigate(Screen.Settings);
                    return;
                }
                shell.Captions.Toggle();
                break;
            case ToolbarAction.Composer:
                Settings.ShowComposer = !Settings.ShowComposer;
                shell.ConfigureChat();
                shell.ScheduleSave();
                break;
            case ToolbarAction.Pause:
                Feed.TogglePause();
                break;
            case ToolbarAction.OnlyUnread:
                Settings.OnlyUnread = !Feed.OnlyUnread;
                shell.ConfigureChat();
                shell.ScheduleSave();
                break;
            case ToolbarAction.MarkRead:
                Feed.MarkRead(FeedGroup.Messages);
                break;
            case ToolbarAction.MarkCurrentRead:
                Feed.MarkRead(Scope);
                break;
            case ToolbarAction.AddPanel:
                shell.Timeline.Workspace.OpenAdd(anchor);
                break;
            case ToolbarAction.Presets:
                shell.ChangeMode();
                break;
            case ToolbarAction.Settings:
                shell.Navigate(Screen.Settings);
                break;
            case ToolbarAction.Hide:
                shell.Window.ToggleWindow();
                break;
            case ToolbarAction.Exit:
                shell.Window.Close();
                break;
        }
        shell.UpdatePreferences();
    }
}
