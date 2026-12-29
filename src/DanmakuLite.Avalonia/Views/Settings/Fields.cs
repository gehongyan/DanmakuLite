namespace DanmakuLite.Desktop.Views.Settings;

internal static class Fields
{
    internal static Border Section(string title, params Control[] contents)
    {
        StackPanel body = Ui.Stack(6, Ui.Text(title, "section"));
        body.Children.AddRange(contents);
        return Ui.Card(body);
    }

    internal static Grid Line(string label, Control value)
    {
        Grid row = Ui.Row("*,Auto", Ui.Text(label), value);
        row.ColumnSpacing = 9;
        return row;
    }

    internal static CheckBox Toggle(string title, bool value, Action<bool> changed)
    {
        CheckBox box = new() { Content = title, IsChecked = value, MinHeight = 27 };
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

    internal static Grid Options(string[] labels, int selected, Action<int> changed)
    {
        Button[] buttons = new Button[labels.Length];
        for (int i = 0; i < labels.Length; i++)
        {
            int index = i;
            Button option = Ui.Button(labels[i], () =>
            {
                if (selected == index)
                {
                    return;
                }
                buttons[selected].Classes.Remove("active");
                selected = index;
                buttons[index].Classes.Add("active");
                changed(index);
            }, "segment");
            option.HorizontalAlignment = HorizontalAlignment.Stretch;
            option.Classes.Set("active", i == selected);
            buttons[i] = option;
        }
        Grid row = Ui.Row(string.Join(',', Enumerable.Repeat("*", labels.Length)), buttons);
        row.ColumnSpacing = 4;
        return row;
    }
}
