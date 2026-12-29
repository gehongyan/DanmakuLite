using DanmakuLite.Desktop.Shell;
using DanmakuLite.Interop;

namespace DanmakuLite.Desktop.Views.Settings;

internal sealed class HotKeyEditor(DesktopShell shell)
{
    private readonly Button _record = new() { MinHeight = 27, Height = 27, Classes = { "soft" } };
    private readonly Button _clear = new() { Content = "清除", Classes = { "link" } };
    private readonly TextBlock _state = Ui.Text("", "subtle", true);
    private bool _listening;

    internal Control Build()
    {
        _record.Click += (_, _) =>
        {
            _listening = true;
            _record.Focus();
            _record.Content = "按下组合键";
            _state.Text = "按 Esc 取消。使用功能键，或搭配 Ctrl、Alt。";
            _state.IsVisible = true;
        };
        _record.LostFocus += (_, _) => Reset();
        _record.KeyDown += Pressed;
        _clear.Click += (_, _) => Set("");
        Reset();
        Grid row = Fields.Line("老板键", Ui.Inline(5, _record, _clear));
        row.Height = 37;
        return Ui.Stack(0, row, Fields.Rule(), _state);
    }

    private void Reset()
    {
        _listening = false;
        string key = shell.Settings.HotKey;
        _record.Content = key.Length > 0 ? key : "点击设置";
        _clear.IsVisible = key.Length > 0;
        _state.Text = !shell.Context.Demo && key.Length > 0 && !shell.Window.HotKeyActive
            ? "组合键已被占用，请重新录入" : "";
        ToolTip.SetTip(_record, shell.Context.Demo ? "演示模式不注册全局热键" : "设置隐藏与还原的快捷键");
        _state.IsVisible = _state.Text.Length > 0;
    }

    private void Pressed(object? sender, KeyEventArgs e)
    {
        if (!_listening)
        {
            return;
        }
        e.Handled = true;
        if (e.Key == Key.Escape)
        {
            Reset();
        }
        else if (e.Key is not (Key.LeftCtrl or Key.RightCtrl or Key.LeftShift or Key.RightShift
            or Key.LeftAlt or Key.RightAlt or Key.LWin or Key.RWin))
        {
            if (TryParse(e.Key, e.KeyModifiers, out string shortcut))
            {
                Set(shortcut);
            }
            else
            {
                _state.Text = "无法使用此组合，请尝试其他快捷键";
            }
        }
    }

    internal static bool TryParse(Key key, KeyModifiers modifiers, out string result)
    {
        result = "";
        const KeyModifiers allowed = KeyModifiers.Control | KeyModifiers.Alt | KeyModifiers.Shift;
        string text = (modifiers.HasFlag(KeyModifiers.Control) ? "Ctrl+" : "")
            + (modifiers.HasFlag(KeyModifiers.Alt) ? "Alt+" : "")
            + (modifiers.HasFlag(KeyModifiers.Shift) ? "Shift+" : "") + key;
        if ((modifiers & ~allowed) != 0 || !DesktopShortcut.TryParse(text, out DesktopShortcut shortcut))
        {
            return false;
        }
        result = shortcut.ToString();
        return true;
    }

    private void Set(string gesture)
    {
        if (shell.Window.TrySetHotKey(gesture))
        {
            Reset();
        }
        else
        {
            _state.Text = "组合键已被占用，原有设置仍保留";
            _state.IsVisible = true;
        }
    }
}
