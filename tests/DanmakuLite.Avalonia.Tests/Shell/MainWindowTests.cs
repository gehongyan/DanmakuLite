using DanmakuLite.Desktop.Shell;
using DanmakuLite.Services.Persistence;

namespace DanmakuLite.Desktop.Tests.Shell;

[Collection(nameof(UiCollection))]
public sealed class MainWindowTests(UiHost ui)
{
    [Fact]
    public Task DemoNavigatesAndRestoresNormalBounds() => ui.RunAsync(async () =>
    {
        MainWindow window = new(demo: true, play: false);
        DesktopShell shell = window.Shell;
        try
        {
            window.Show();
            await window.Ready;
            await Render("client");
            Assert.Null(window.Context.Store);
            Assert.Null(window.Context.Client);
            Assert.Equal(Screen.Chat, shell.Page);
            Assert.Equal(SampleRoom.First, shell.Session?.Room.RoomId);
            Assert.True(shell.Timeline.Workspace.Split);
            Assert.True(shell.Timeline.Feed.TotalUnread > 0);
            Size normal = window.ClientSize;
            MessageTimeline timeline = shell.Timeline.Feed.Timeline;
            shell.Navigate(Screen.Settings);
            await Render("settings");
            Assert.True(window.Width >= normal.Width);
            window.Width = 396;
            await Render("settings-small");
            window.Width = 840;
            await Render("settings-restored");
            shell.ChangeMode();
            shell.Back();
            await Render("viewer");
            Assert.Equal(normal, window.ClientSize);
            Assert.False(shell.Timeline.Workspace.Split);
            shell.Show(Screen.Chat, true);
            await Render("mini");
            Assert.True(window.ClientSize.Height < 100);
            shell.Back();
            await Render("restored");
            Assert.Equal(normal, window.ClientSize);
            shell.Navigate(Screen.Rooms);
            await Render("rooms");
            shell.Navigate(Screen.Settings);
            await Render("settings-viewer");
            shell.Back();
            Assert.Equal(Screen.Rooms, shell.Page);
            shell.Back();
            Assert.Equal(Screen.Chat, shell.Page);
            Assert.Same(timeline, shell.Timeline.Feed.Timeline);
            window.Width = 336;
            window.Height = 448;
            await Render("compact");
        }
        finally
        {
            window.Close();
        }

        async Task Render(string name)
        {
            window.UpdateLayout();
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
            UiHost.Render(window, name);
        }
    });

    [Fact]
    public Task EmptyStoreShowsGuestAndPersistsOrdinaryDimensionsOnly() => ui.RunAsync(async () =>
    {
        DirectoryInfo folder = Directory.CreateTempSubdirectory("danmaku-desktop-");
        LocalStore store = new(folder.FullName);
        MainWindow window = new(demo: false, store: store, native: false);
        try
        {
            try
            {
                window.Show();
                await window.Ready;
                Assert.Null(window.Context.Accounts.Current);
                Assert.Equal(Screen.Rooms, window.Shell.Page);
                window.Width = 408;
                window.Height = 515;
                UiHost.Render(window, "guest");
                window.Shell.Navigate(Screen.Settings);
                window.Context.Settings.Opacity = 74;
                window.Shell.ApplySettings();
                UiHost.Render(window, "guest-settings");
            }
            finally
            {
                window.Close();
            }
            AppSettings restored = store.ReadSettings();
            Assert.Equal(408, restored.Width);
            Assert.Equal(515, restored.Height);
            Assert.Equal(74, restored.Opacity);
            Assert.Null(store.ReadSession());
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    });
}
