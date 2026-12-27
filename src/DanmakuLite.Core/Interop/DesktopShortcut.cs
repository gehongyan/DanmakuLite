using System.Collections.Frozen;

namespace DanmakuLite.Interop;

// 以 Windows 虚拟键码保存快捷键语义，避免配置文件绑定某个界面框架的枚举值。
internal readonly record struct DesktopShortcut
{
    private const uint Alt = 1;
    private const uint Control = 2;
    private const uint Shift = 4;
    private static readonly FrozenDictionary<uint, string> Keys = BuildKeys();
    private static readonly FrozenDictionary<string, uint> Codes = BuildCodes();

    private DesktopShortcut(uint virtualKey, uint modifiers)
    {
        VirtualKey = virtualKey;
        NativeModifiers = modifiers;
    }

    internal uint VirtualKey { get; }
    internal uint NativeModifiers { get; }

    internal static bool TryCreate(uint key, uint modifiers, out DesktopShortcut gesture)
    {
        gesture = default;
        // F12 由调试器保留。普通输入键至少搭配 Ctrl 或 Alt。
        if ((modifiers & ~(Control | Alt | Shift)) != 0 || key == 0x7B || !Keys.ContainsKey(key)
            || key is not (>= 0x70 and <= 0x87) && (modifiers & (Control | Alt)) == 0
            || key == 0x73 && (modifiers & Alt) != 0
            || key == 0x20 && modifiers == Alt
            || key == 0x2E && (modifiers & (Control | Alt)) == (Control | Alt))
        {
            return false;
        }

        gesture = new DesktopShortcut(key, modifiers);
        return true;
    }

    internal static bool TryParse(string? text, out DesktopShortcut gesture)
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

        uint modifiers = 0;
        for (int i = 0; i < parts.Length - 1; i++)
        {
            uint modifier = parts[i].ToUpperInvariant() switch
            {
                "CTRL" => Control,
                "ALT" => Alt,
                "SHIFT" => Shift,
                _ => 0
            };
            if (modifier == 0 || (modifiers & modifier) != 0)
            {
                return false;
            }

            modifiers |= modifier;
        }

        string name = parts[^1];
        return Codes.TryGetValue(name, out uint key) && TryCreate(key, modifiers, out gesture);
    }

    public override string ToString() =>
        ((NativeModifiers & Control) != 0 ? "Ctrl+" : "")
        + ((NativeModifiers & Alt) != 0 ? "Alt+" : "")
        + ((NativeModifiers & Shift) != 0 ? "Shift+" : "")
        + Keys.GetValueOrDefault(VirtualKey, "");

    private static FrozenDictionary<uint, string> BuildKeys()
    {
        Dictionary<uint, string> keys = new()
        {
            [0x08] = "Back",
            [0x0D] = "Enter",
            [0x13] = "Pause",
            [0x20] = "Space",
            [0x2D] = "Insert",
            [0x2E] = "Delete",
            [0xE2] = "OemBackslash"
        };

        AddRange(0x21, "PageUp", "PageDown", "End", "Home", "Left", "Up", "Right", "Down");
        AddRange(0x6A, "Multiply", "Add", "Separator", "Subtract", "Decimal", "Divide");
        AddRange(0xBA, "Oem1", "OemPlus", "OemComma", "OemMinus", "OemPeriod",
            "OemQuestion", "Oem3", "AbntC1", "AbntC2");
        AddRange(0xDB, "OemOpenBrackets", "Oem5", "Oem6", "OemQuotes", "Oem8");
        for (uint i = 0; i < 26; i++)
        {
            keys.Add(0x41 + i, ((char)('A' + i)).ToString());
        }
        for (uint i = 0; i < 10; i++)
        {
            keys.Add(0x30 + i, ((char)('0' + i)).ToString());
            keys.Add(0x60 + i, $"NumPad{i}");
        }
        for (uint i = 0; i < 24; i++)
        {
            keys.Add(0x70 + i, $"F{i + 1}");
        }
        return keys.ToFrozenDictionary();

        void AddRange(uint start, params string[] names)
        {
            foreach (string name in names)
            {
                keys.Add(start++, name);
            }
        }
    }

    private static FrozenDictionary<string, uint> BuildCodes()
    {
        Dictionary<string, uint> names = new(StringComparer.OrdinalIgnoreCase)
        {
            ["Return"] = 0x0D,
            ["Prior"] = 0x21,
            ["Next"] = 0x22,
            ["OemSemicolon"] = 0xBA,
            ["Oem2"] = 0xBF,
            ["OemTilde"] = 0xC0,
            ["Oem4"] = 0xDB,
            ["OemPipe"] = 0xDC,
            ["OemCloseBrackets"] = 0xDD,
            ["Oem7"] = 0xDE,
            ["Oem102"] = 0xE2
        };
        foreach ((uint key, string name) in Keys)
        {
            names.Add(name, key);
            if (key is >= 0x30 and <= 0x39)
            {
                names.Add($"D{name}", key);
            }
        }
        return names.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
    }
}
