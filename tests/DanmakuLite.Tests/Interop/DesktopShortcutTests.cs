using System.Windows.Input;
using DanmakuLite.Interop;

namespace DanmakuLite.Tests.Interop;

public class DesktopShortcutTests
{
    [Fact]
    public void ExistingKeyNamesRemainReadableByBothClients()
    {
        foreach (string name in Enum.GetNames<Key>())
        {
            Key key = Enum.Parse<Key>(name);
            if (key is not (>= Key.Oem1 and <= Key.Oem102 or >= Key.NumPad0 and <= Key.Divide
                or >= Key.PageUp and <= Key.Down or Key.Enter))
            {
                continue;
            }

            Assert.True(DesktopShortcut.TryParse($"Ctrl+{name}", out DesktopShortcut value), name);
            Assert.Equal((uint)KeyInterop.VirtualKeyFromKey(key), value.VirtualKey);
            Assert.True(HotKeyGesture.TryCreate(key, ModifierKeys.Control, out HotKeyGesture wpf));
            Assert.Equal(value, wpf.Shortcut);
            Assert.True(DesktopShortcut.TryParse(value.ToString(), out DesktopShortcut roundTrip));
            Assert.Equal(value, roundTrip);
        }
    }

    [Fact]
    public void SharedApplicationLayerDoesNotRequireDesktopFrameworks()
    {
        string?[] references = typeof(DesktopShortcut).Assembly.GetReferencedAssemblies()
            .Select(reference => reference.Name)
            .ToArray();
        Assert.DoesNotContain(references, name => name is "PresentationCore" or "PresentationFramework"
            or "WindowsBase" or "System.Windows.Forms" || name?.StartsWith("Avalonia.", StringComparison.Ordinal) == true);
    }
}
