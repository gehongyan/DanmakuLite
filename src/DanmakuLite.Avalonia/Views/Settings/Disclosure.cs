namespace DanmakuLite.Desktop.Views.Settings;

// 展开时才创建编辑控件。折叠后保留用户当前选择，切换模式时整组重新装载。
internal sealed class Disclosure : StackPanel
{
    private readonly Func<Control> _build;
    private readonly Button _button;
    private readonly TextBlock _summary = Ui.Text("", "subtle");
    private readonly TextBlock _arrow = Ui.Glyph("\uE70D", 12);
    private Control? _editor;

    internal Disclosure(string title, Func<Control> build)
    {
        _build = build;
        _summary.HorizontalAlignment = HorizontalAlignment.Right;
        _arrow.Classes.Add("chevron");
        _arrow.Margin = new Thickness(9, 0, 1, 0);
        _button = Ui.Button(title, Toggle, "disclosure");
        _button.Content = Ui.Row("Auto,*,Auto", Ui.Text(title), _summary, _arrow);
        Avalonia.Automation.AutomationProperties.SetName(_button, title);
        Children.Add(_button);
    }

    internal string? Summary
    {
        set => _summary.Text = value;
    }

    internal void Toggle()
    {
        if (_editor == null)
        {
            _editor = _build();
            Children.Add(_editor);
        }
        else
        {
            _editor.IsVisible = !_editor.IsVisible;
        }
        _arrow.Text = _editor.IsVisible ? "\uE70E" : "\uE70D";
        _button.Classes.Set("expanded", _editor.IsVisible);
    }
}
