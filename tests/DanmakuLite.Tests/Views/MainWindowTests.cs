using DanmakuLite.Models.Layout;
using DanmakuLite.Services.Persistence;
using System.IO;
using System.Windows;
using DanmakuLite.Models;
using DanmakuLite.Services;

namespace DanmakuLite.Tests.Views;

[Collection(nameof(WpfCollection))]
public sealed class MainWindowTests(WpfTestHost host)
{
    [Fact]
    public Task SettingsAndLoginUseTemporaryBoundsAndLeaveTheSavedWorkspaceAlone() => host.RunAsync(() =>
    {
        DirectoryInfo folder = Directory.CreateTempSubdirectory("DanmakuLite-");
        try
        {
            LocalStore store = new(folder.FullName);
            AppSettings settings = new() { Width = 790, Height = 430, CheckForUpdates = false };
            settings.SwitchPreset("主播");
            settings.ChatLayout = new() { Columns = 3 };
            store.SaveSettings(settings);
            store.SaveSession("synthetic-offline-session");

            // 不 Show 主窗口，避免触发真实的托盘、网络或登录恢复。
            MainWindow window = new(store) { Left = 60, Top = 80 };
            try
            {
                window.Navigate(Screen.Settings);
                Assert.Equal(Visibility.Visible, window.Settings.Visibility);
                Assert.False(window.Settings.AutoUpdate.IsChecked);
                window.Navigate(Screen.Login);
                Assert.Equal(Visibility.Visible, window.Login.Visibility);
                window.Navigate(Screen.Settings);
                window.Navigate(Screen.Chat);
                Assert.Equal(Screen.Rooms, window.Page);
                Assert.Equal(Visibility.Visible, window.Rooms.Visibility);
                Assert.False(window.IsLoaded);
            }
            finally
            {
                window.Exit();
            }

            AppSettings saved = store.ReadSettings();
            Assert.Equal(790, saved.Width);
            Assert.Equal(430, saved.Height);
            Assert.Equal("主播", saved.CurrentPreset);
            Assert.Equal(3, saved.ChatLayout.Columns);
            Assert.Equal("synthetic-offline-session", store.ReadSession());
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    });
}
