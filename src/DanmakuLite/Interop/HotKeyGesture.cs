namespace DanmakuLite.Interop;

internal readonly record struct HotKeyGesture(DesktopShortcut Shortcut)
{
    internal uint VirtualKey => Shortcut.VirtualKey;
    internal uint NativeModifiers => Shortcut.NativeModifiers;

    internal static bool TryCreate(Key key, ModifierKeys modifiers, out HotKeyGesture gesture)
    {
        uint virtualKey = (uint)KeyInterop.VirtualKeyFromKey(key);
        bool valid = DesktopShortcut.TryCreate(virtualKey, (uint)modifiers, out DesktopShortcut shortcut);
        gesture = new HotKeyGesture(shortcut);
        return valid;
    }

    internal static bool TryParse(string? text, out HotKeyGesture gesture)
    {
        bool valid = DesktopShortcut.TryParse(text, out DesktopShortcut shortcut);
        gesture = new HotKeyGesture(shortcut);
        return valid;
    }

    public override string ToString() => Shortcut.ToString();
}
