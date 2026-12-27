namespace DanmakuLite.Desktop.Views.Feed;

// 消息行自己就是 ListBoxItem，保留选择、键盘和辅助功能，避免为每条消息另建内容模板。
internal sealed class MessageList(RowHost rows) : ListBox
{
    protected override Type StyleKeyOverride => typeof(ListBox);

    protected override Control CreateContainerForItemOverride(object? item, int index, object? recycleKey) =>
        new MessageRow(rows);
}
