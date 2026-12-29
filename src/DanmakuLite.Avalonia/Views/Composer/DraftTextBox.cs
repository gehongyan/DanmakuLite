namespace DanmakuLite.Desktop.Views.Composer;

internal sealed class DraftTextBox : TextBox
{
    protected override Type StyleKeyOverride => typeof(TextBox);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key is not (Key.Up or Key.Down) || e.KeyModifiers is not (KeyModifiers.None or KeyModifiers.Shift))
        {
            base.OnKeyDown(e);
            return;
        }

        // 复用原生 Home/End 对选区方向、滚动和输入法预编辑的处理，不向窗口重复发送按键。
        bool home = e.Key == Key.Up;
        KeyEventArgs mapped = new()
        {
            Key = home ? Key.Home : Key.End,
            PhysicalKey = home ? PhysicalKey.Home : PhysicalKey.End,
            KeyModifiers = e.KeyModifiers,
            KeyDeviceType = e.KeyDeviceType,
            RoutedEvent = KeyDownEvent,
            Source = this
        };
        base.OnKeyDown(mapped);
        e.Handled = mapped.Handled;
    }
}
