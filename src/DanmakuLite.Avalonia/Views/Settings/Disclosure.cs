namespace DanmakuLite.Desktop.Views.Settings;

// 首次展开才创建编辑控件。折叠后保留用户当前选择，切换模式时整组重新装载。
internal sealed class Disclosure : StackPanel
{
    private readonly Func<Control> _build;
    private readonly Button _button;
    private readonly TextBlock _summary = Ui.Text("", "subtle");
    private readonly TextBlock _arrow = Ui.Glyph("\uE76C", 11);
    private Control? _editor;

    internal Disclosure(string title, Func<Control> build)
    {
        _build = build;
        Spacing = 5;
        _button = Ui.Button(title, Toggle);
        _button.HorizontalAlignment = HorizontalAlignment.Stretch;
        _button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        _button.Padding = new Thickness(2, 4);
        _button.Content = Ui.Row("*,Auto,22", Ui.Text(title), _summary, _arrow);
        Ui.Hint(_button, title);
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
        _arrow.Text = _editor.IsVisible ? "\uE70D" : "\uE76C";
        _button.Classes.Set("active", _editor.IsVisible);
    }
}
