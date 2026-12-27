using System.Windows.Automation;
using DanmakuLite.Models.Settings;

namespace DanmakuLite.Views.Toolbar;

internal partial class ToolbarSettingRow
{
    internal event Action<ToolbarVisibility>? ModeSelected;

    internal ToolbarSettingRow() => InitializeComponent();

    internal void Display(ToolbarItem item, bool canMoveUp, bool canMoveDown)
    {
        Tag = item.Action;
        Label.Text = item.Label;
        Glyph.Text = ShortcutBar.Glyph(item.Action);
        MoveUp.IsEnabled = canMoveUp;
        MoveDown.IsEnabled = canMoveDown;
        AutomationProperties.SetName(DragHandle, $"拖动{item.Label}");
        AutomationProperties.SetName(MoveUp, $"上移{item.Label}");
        AutomationProperties.SetName(MoveDown, $"下移{item.Label}");

        foreach (RadioButton option in Choices.Children)
        {
            option.IsChecked = option.Tag is ToolbarVisibility mode && item.Visibility == mode;
            AutomationProperties.SetName(option, $"{item.Label} · {option.Content}");
        }
    }

    internal void SetNarrow(bool narrow)
    {
        ChoicesColumn.Width = new GridLength(narrow ? 0 : 114);
        ChoicesRow.Height = new GridLength(narrow ? 34 : 0);
        Modes.Margin = new Thickness(narrow ? 0 : 4, 0, 0, 0);
        SetColumn(Modes, narrow ? 0 : 4);
        SetColumnSpan(Modes, narrow ? 4 : 1);
        SetRow(Modes, narrow ? 1 : 0);
    }

    private void HandleKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && DragHandle.IsDragging)
        {
            DragHandle.CancelDrag();
            e.Handled = true;
        }
    }

    private void ChoiceClicked(object sender, RoutedEventArgs e)
    {
        if (sender is RadioButton { Tag: ToolbarVisibility mode })
        {
            ModeSelected?.Invoke(mode);
        }
    }
}
