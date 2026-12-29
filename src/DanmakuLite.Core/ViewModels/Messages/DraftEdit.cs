namespace DanmakuLite.ViewModels.Messages;

// 两端沿用各自文本框的编辑命令，只共用菜单文案、符号和快捷键提示。
internal readonly record struct DraftEdit(string Label, string Icon, string Shortcut)
{
    internal static readonly DraftEdit Undo = new("撤销", "\uE7A7", "Ctrl+Z");
    internal static readonly DraftEdit Redo = new("重做", "\uE7A6", "Ctrl+Y");
    internal static readonly DraftEdit Cut = new("剪切", "\uE8C6", "Ctrl+X");
    internal static readonly DraftEdit Copy = new("复制", "\uE8C8", "Ctrl+C");
    internal static readonly DraftEdit Paste = new("粘贴", "\uE77F", "Ctrl+V");
    internal static readonly DraftEdit Delete = new("删除", "\uE74D", "Delete");
    internal static readonly DraftEdit SelectAll = new("全选", "\uE8B3", "Ctrl+A");
}
