using static DanmakuLite.Interop.NativeMethods;

namespace DanmakuLite.Interop;

internal readonly record struct HotKeyGesture(Key Key, ModifierKeys Modifiers)
{
    private const ModifierKeys Allowed = ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Shift;

    internal uint VirtualKey => (uint)KeyInterop.VirtualKeyFromKey(Key);
    internal uint NativeModifiers =>
        (Modifiers.HasFlag(ModifierKeys.Control) ? ModControl : 0) |
        (Modifiers.HasFlag(ModifierKeys.Alt) ? ModAlt : 0) |
        (Modifiers.HasFlag(ModifierKeys.Shift) ? ModShift : 0);

    internal static bool TryCreate(Key key, ModifierKeys modifiers, out HotKeyGesture gesture)
    {
        gesture = default;
        // F12 由 Windows 调试器保留，普通输入键至少搭配 Ctrl 或 Alt。
        if ((modifiers & ~Allowed) != 0 || key == Key.F12)
        {
            return false;
        }

        if (key is not (>= Key.F1 and <= Key.F24))
        {
            if ((modifiers & (ModifierKeys.Control | ModifierKeys.Alt)) == 0)
            {
                return false;
            }

            if (key is not (>= Key.A and <= Key.Z or >= Key.D0 and <= Key.D9 or
                >= Key.NumPad0 and <= Key.Divide or >= Key.PageUp and <= Key.Down or
                >= Key.Oem1 and <= Key.Oem102 or Key.Back or Key.Enter or Key.Space or
                Key.Insert or Key.Delete or Key.Pause))
            {
                return false;
            }
        }
        if (modifiers.HasFlag(ModifierKeys.Alt) && key == Key.F4 ||
            modifiers == ModifierKeys.Alt && key == Key.Space ||
            modifiers.HasFlag(ModifierKeys.Control | ModifierKeys.Alt) && key == Key.Delete)
        {
            return false;
        }

        gesture = new HotKeyGesture(key, modifiers);
        return true;
    }

    internal static bool TryParse(string? text, out HotKeyGesture gesture)
    {
        gesture = default;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        string[] parts = text.Split('+', StringSplitOptions.TrimEntries);
        if (parts.Length > 4)
        {
            return false;
        }

        ModifierKeys modifiers = ModifierKeys.None;
        for (int i = 0; i < parts.Length - 1; i++)
        {
            ModifierKeys modifier = parts[i].ToUpperInvariant() switch
            {
                "CTRL" => ModifierKeys.Control,
                "ALT" => ModifierKeys.Alt,
                "SHIFT" => ModifierKeys.Shift,
                _ => ModifierKeys.None
            };
            if (modifier == ModifierKeys.None || modifiers.HasFlag(modifier))
            {
                return false;
            }

            modifiers |= modifier;
        }

        string name = parts[^1];
        if (name.Length == 1 && char.IsAsciiDigit(name[0]))
        {
            return TryCreate(Key.D0 + (name[0] - '0'), modifiers, out gesture);
        }
        // 禁止把数字或逗号分隔的组合当成枚举值解析。
        return name.Length != 0 && char.IsAsciiLetter(name[0]) && !name.Contains(',') &&
            Enum.TryParse<Key>(name, true, out Key key) && TryCreate(key, modifiers, out gesture);
    }

    public override string ToString()
    {
        string name = Key switch
        {
            >= Key.D0 and <= Key.D9 => Key.ToString()[1..],
            Key.PageUp => "PageUp",
            Key.PageDown => "PageDown",
            Key.Enter => "Enter",
            _ => Key.ToString()
        };
        return (Modifiers.HasFlag(ModifierKeys.Control) ? "Ctrl+" : "") +
               (Modifiers.HasFlag(ModifierKeys.Alt) ? "Alt+" : "") +
               (Modifiers.HasFlag(ModifierKeys.Shift) ? "Shift+" : "") + name;
    }
}
