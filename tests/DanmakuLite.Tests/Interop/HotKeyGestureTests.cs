using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using DanmakuLite.Interop;
using DanmakuLite.Tests.Views;
using static DanmakuLite.Interop.NativeMethods;

namespace DanmakuLite.Tests.Interop;

[Collection(nameof(WpfCollection))]
public class HotKeyGestureTests(WpfTestHost host)
{
    [Theory]
    [InlineData("alt + CTRL + z", "Ctrl+Alt+Z", 0x5A, 3)]
    [InlineData("Alt+Shift+M", "Alt+Shift+M", 0x4D, 5)]
    [InlineData("Shift+CTRL+f8", "Ctrl+Shift+F8", 0x77, 6)]
    [InlineData("Ctrl+Alt+Shift+R", "Ctrl+Alt+Shift+R", 0x52, 7)]
    [InlineData("Alt+1", "Alt+1", 0x31, 1)]
    [InlineData("Ctrl+D0", "Ctrl+0", 0x30, 2)]
    [InlineData("Ctrl+NumPad1", "Ctrl+NumPad1", 0x61, 2)]
    [InlineData("Ctrl+PageUp", "Ctrl+PageUp", 0x21, 2)]
    [InlineData("Ctrl+Return", "Ctrl+Enter", 0x0D, 2)]
    [InlineData("F1", "F1", 0x70, 0)]
    [InlineData("Shift+F24", "Shift+F24", 0x87, 4)]
    public void RecordedHotKeyRoundTripsToWin32(string text, string canonical, uint virtualKey, uint modifiers)
    {
        Assert.True(HotKeyGesture.TryParse(text, out HotKeyGesture gesture));
        Assert.Equal(canonical, gesture.ToString());
        Assert.Equal(virtualKey, gesture.VirtualKey);
        Assert.Equal(modifiers, gesture.NativeModifiers);
        Assert.True(HotKeyGesture.TryParse(canonical, out HotKeyGesture parsed));
        Assert.Equal(gesture, parsed);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Ctrl")]
    [InlineData("Ctrl++Z")]
    [InlineData("Ctrl+Ctrl+Z")]
    [InlineData("Win+Z")]
    [InlineData("Ctrl+65")]
    [InlineData("Ctrl+A,B")]
    [InlineData("Ctrl+LeftShift")]
    [InlineData("Ctrl+System")]
    [InlineData("Ctrl+Unknown")]
    [InlineData("Alt+Tab")]
    [InlineData("Ctrl+Escape")]
    [InlineData("Alt+F4")]
    [InlineData("Alt+Space")]
    [InlineData("Ctrl+Alt+Delete")]
    [InlineData("F12")]
    [InlineData("Ctrl+F12")]
    public void MalformedOrReservedShortcutsDoNotRegister(string? text) =>
        Assert.False(HotKeyGesture.TryParse(text, out _));

    [Fact]
    public void NormalTypingAndWindowsShortcutsAreRejected()
    {
        Assert.False(HotKeyGesture.TryCreate(Key.A, ModifierKeys.None, out _));
        Assert.False(HotKeyGesture.TryCreate(Key.D1, ModifierKeys.Shift, out _));
        Assert.False(HotKeyGesture.TryCreate(Key.F9, ModifierKeys.Windows, out _));
        Assert.False(HotKeyGesture.TryCreate(Key.None, ModifierKeys.Control, out _));
        Assert.True(HotKeyGesture.TryCreate(Key.Z, ModifierKeys.Control | ModifierKeys.Alt, out HotKeyGesture gesture));
        Assert.Equal("Ctrl+Alt+Z", gesture.ToString());
    }

    [Fact]
    public Task ConflictsKeepOldBindingAndDisablingReleasesIt() => host.RunAsync(() =>
    {
        Window window = new()
        { ShowInTaskbar = false };
        using HwndSource probe = new(new HwndSourceParameters("DanmakuLite hot key test") { WindowStyle = 0 });
        const uint mods = ModControl | ModShift | ModAlt | ModNoRepeat;
        bool Reserve(int f) => RegisterHotKey(probe.Handle, f, mods, (uint)(0x70 + f - 1)) != 0;
        try
        {
            static void NoOp()
            { }
            using DesktopIntegration desktop = new(window, NoOp, NoOp, NoOp, NoOp, NoOp);
            Assert.True(desktop.TrySetHotKey(""));
            // 仅使用第二个测试窗口成功申请的组合，避免占用用户已有快捷键。
            List<int> keys = Enumerable.Range(13, 12).Reverse().Where(Reserve).Take(2).ToList();
            Assert.Equal(2, keys.Count);
            int old = keys[0], next = keys[1];
            Assert.NotEqual(0, UnregisterHotKey(probe.Handle, old));
            Assert.True(desktop.TrySetHotKey($"Ctrl+Alt+Shift+F{old}"));
            Assert.True(desktop.TrySetHotKey($"Shift+Alt+Ctrl+F{old}"));
            Assert.False(desktop.TrySetHotKey("Ctrl+Ctrl+R"));
            Assert.False(desktop.TrySetHotKey($"Ctrl+Alt+Shift+F{next}"));
            Assert.False(Reserve(old));

            Assert.NotEqual(0, UnregisterHotKey(probe.Handle, next));
            Assert.True(desktop.TrySetHotKey($"Ctrl+Alt+Shift+F{next}"));
            Assert.True(Reserve(old));
            Assert.True(desktop.TrySetHotKey(""));
            Assert.True(Reserve(next));
        }
        finally
        {
            foreach (int id in Enumerable.Range(13, 12))
            {
                UnregisterHotKey(probe.Handle, id);
            }

            window.Close();
        }
    });
}
