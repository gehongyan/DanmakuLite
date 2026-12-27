using System.IO;
using System.Windows;
using System.Windows.Controls;
using DanmakuLite.Models;
using DanmakuLite.Models.Settings;
using DanmakuLite.Services.Persistence;

namespace DanmakuLite.Tests.Views;

[Collection(nameof(WpfCollection))]
public sealed class ShortcutCoordinatorTests(WpfTestHost host)
{
    [Fact]
    public Task MenuAndWorkspaceShareTheSelectedModesSettings() => host.RunAsync(() =>
    {
        DirectoryInfo folder = Directory.CreateTempSubdirectory("DanmakuLite-");
        try
        {
            LocalStore store = new(folder.FullName);
            store.SaveSettings(new AppSettings { CheckForUpdates = false });
            MainWindow window = new(store);
            try
            {
                window.Navigate(Screen.Settings);
                Assert.Same(window.HeaderActions.Menu, window.Header.ContextMenu);
                Assert.False(Command(window, ToolbarAction.AddPanel).IsEnabled);
                Assert.False(Command(window, ToolbarAction.OnlyUnread).IsEnabled);
                Assert.True(window.Topmost);
                Invoke(window, ToolbarAction.Pin);
                Assert.False(window.Topmost);
                Assert.False(window.Settings.OnTop.IsChecked);

                Invoke(window, ToolbarAction.Presets);
                Assert.True(Command(window, ToolbarAction.OnlyUnread).IsEnabled);
                Invoke(window, ToolbarAction.OnlyUnread);
                Assert.True(window.Chat.OnlyUnread);
                Assert.True(window.Settings.OnlyUnread.IsChecked);
                Assert.True(Command(window, ToolbarAction.OnlyUnread).IsChecked);
                Invoke(window, ToolbarAction.Composer);
                Assert.False(window.Settings.ShowComposer.IsChecked);
                Assert.False(Command(window, ToolbarAction.Composer).IsChecked);

                Invoke(window, ToolbarAction.Presets);
                Assert.False(window.Chat.OnlyUnread);
                Assert.True(window.Settings.ShowComposer.IsChecked);
                Assert.False(window.Topmost);
            }
            finally
            {
                window.Exit();
            }

            AppSettings saved = store.ReadSettings();
            Assert.Equal("观众", saved.CurrentPreset);
            Assert.False(saved.OnTop);
            Assert.True(saved.ShowComposer);
            saved.SwitchPreset("主播");
            Assert.True(saved.OnlyUnread);
            Assert.False(saved.ShowComposer);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    });

    private static MenuItem Command(MainWindow window, ToolbarAction action) =>
        window.HeaderActions.Menu.Items.OfType<MenuItem>().Single(item => Equals(item.Tag, action));

    private static void Invoke(MainWindow window, ToolbarAction action)
    {
        MenuItem command = Command(window, action);
        Assert.True(command.IsEnabled);
        command.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
    }
}
