using System.Windows.Automation;
using System.Windows.Documents;
using DanmakuLite.ViewModels.Messages;

namespace DanmakuLite.Views.Messages;

internal sealed class DraftEditMenu : ContextMenu
{
    internal DraftEditMenu(TextBox input, string name = "编辑弹幕")
    {
        SetResourceReference(StyleProperty, "ActionMenu");
        AutomationProperties.SetName(this, name);
        Add(DraftEdit.Undo, ApplicationCommands.Undo);
        Add(DraftEdit.Redo, ApplicationCommands.Redo);
        Items.Add(new Separator());
        Add(DraftEdit.Cut, ApplicationCommands.Cut);
        Add(DraftEdit.Copy, ApplicationCommands.Copy);
        Add(DraftEdit.Paste, ApplicationCommands.Paste);
        MenuItem delete = Add(DraftEdit.Delete, EditingCommands.Delete);
        Items.Add(new Separator());
        MenuItem selectAll = Add(DraftEdit.SelectAll, ApplicationCommands.SelectAll);
        Opened += (_, _) =>
        {
            // 菜单中的删除只作用于选区，不删除光标后的字符。
            delete.IsEnabled = input.SelectionLength > 0 && !input.IsReadOnly;
            selectAll.IsEnabled = input.Text.Length > 0;
        };

        MenuItem Add(DraftEdit edit, RoutedCommand command)
        {
            MenuItem item = new()
            {
                Header = edit.Label,
                Icon = edit.Icon,
                InputGestureText = edit.Shortcut,
                CommandTarget = input,
                Command = command
            };
            Items.Add(item);
            return item;
        }
    }
}
