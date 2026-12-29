using DanmakuLite.Desktop.Shell;

namespace DanmakuLite.Desktop.Tests.Shell;

[Collection(nameof(UiCollection))]
public sealed class DesktopBridgeTests(UiHost ui)
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task TrayStaysRegisteredWhileHiddenAndDetachesOnlyItsOwnIcon(bool existing) => ui.Run(() =>
    {
        Application app = Assert.IsAssignableFrom<Application>(Application.Current);
        TrayIcons? original = TrayIcon.GetIcons(app);
        using TrayIcon other = new() { IsVisible = false };
        TrayIcon.SetIcons(app, existing ? [other] : null);
        Window window = new();
        try
        {
            window.Show();
            using DesktopBridge bridge = new(window, 0, () => { }, () => { }, () => { }, () => { });
            TrayIcons icons = Assert.IsType<TrayIcons>(TrayIcon.GetIcons(app));
            TrayIcon tray = Assert.Single(icons, item => item != other);
            Assert.True(tray.IsVisible);
            Assert.Equal("浮幕 · 桌面弹幕姬", tray.ToolTipText);
            Assert.Equal(5, tray.Menu?.Items.Count);
            window.Hide();
            Assert.Contains(tray, icons);
            Assert.True(tray.IsVisible);
            window.Show();
            Assert.Equal(existing ? 2 : 1, icons.Count);
            bridge.Dispose();
            if (existing)
            {
                Assert.Same(other, Assert.Single(icons));
            }
            else
            {
                Assert.Empty(icons);
            }
        }
        finally
        {
            window.Close();
            TrayIcon.SetIcons(app, original);
        }
    });
}
