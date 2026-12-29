namespace DanmakuLite.Desktop.Views.Settings;

internal static class Fields
{
    internal static TextBlock Title(string title, double top = 8, double bottom = 5) => new()
    {
        Text = title,
        FontSize = 14,
        FontWeight = FontWeight.SemiBold,
        Height = 18,
        VerticalAlignment = VerticalAlignment.Center,
        Margin = new Thickness(0, top, 0, bottom)
    };

    internal static Border Rule(double top = 0, double bottom = 0)
    {
        Border rule = Ui.Rule();
        rule.Margin = new Thickness(0, top, 0, bottom);
        return rule;
    }

    internal static Grid Line(string label, Control value)
    {
        Grid row = Ui.Row("*,Auto", Ui.Text(label), value);
        row.ColumnSpacing = 9;
        return row;
    }

    internal static CheckBox Toggle(string title, bool value, Action<bool> changed)
    {
        CheckBox box = new() { Content = title, IsChecked = value, Height = 32 };
        box.IsCheckedChanged += (_, _) => changed(box.IsChecked == true);
        return box;
    }

    internal static ComboBox Choose(string[] items, int current, Action<int> changed)
    {
        ComboBox box = new()
        {
            ItemsSource = items,
            SelectedIndex = current,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            MinHeight = 29,
            MinWidth = 112,
            Padding = new Thickness(8, 4)
        };
        box.SelectionChanged += (_, _) =>
        {
            if (box.SelectedIndex >= 0)
            {
                changed(box.SelectedIndex);
            }
        };
        return box;
    }
}
