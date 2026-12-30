using Avalonia.Automation;
using DanmakuLite.ViewModels.Messages;

namespace DanmakuLite.Desktop.Views.Composer;

internal static class DraftEditMenu
{
    internal static ContextMenu Create(TextBox input, string name = "编辑弹幕")
    {
        ContextMenu menu = new();
        AutomationProperties.SetName(menu, name);
        MenuItem undo = Item(DraftEdit.Undo, input.Undo);
        MenuItem redo = Item(DraftEdit.Redo, input.Redo);
        MenuItem cut = Item(DraftEdit.Cut, input.Cut);
        MenuItem copy = Item(DraftEdit.Copy, input.Copy);
        MenuItem paste = Item(DraftEdit.Paste, input.Paste);
        MenuItem delete = Item(DraftEdit.Delete, () => input.SelectedText = "");
        MenuItem selectAll = Item(DraftEdit.SelectAll, input.SelectAll);
        menu.ItemsSource = new Control[]
        {
            undo, redo, new Separator(), cut, copy, paste, delete, new Separator(), selectAll
        };
        menu.Opened += (_, _) =>
        {
            undo.IsEnabled = !input.IsReadOnly && input.CanUndo;
            redo.IsEnabled = !input.IsReadOnly && input.CanRedo;
            cut.IsEnabled = input.CanCut;
            copy.IsEnabled = input.CanCopy;
            paste.IsEnabled = input.CanPaste;
            delete.IsEnabled = !input.IsReadOnly && input.SelectionStart != input.SelectionEnd;
            selectAll.IsEnabled = input.Text is { Length: > 0 };
        };
        return menu;

        MenuItem Item(DraftEdit edit, Action apply)
        {
            MenuItem item = Ui.Menu(edit.Label, () =>
            {
                input.Focus();
                apply();
            }, edit.Icon);
            item.InputGesture = KeyGesture.Parse(edit.Shortcut);
            return item;
        }
    }
}
