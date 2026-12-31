using HistoryNode = System.Collections.Generic.LinkedListNode<DanmakuLite.Bilibili.Messages.TimelineEntry>;

namespace DanmakuLite.Bilibili.Messages.Timeline;

// 单类和组合只索引原始节点。移动队首时复用索引节点，不复制消息、昵称或图片。
internal sealed class HistoryWindow(uint key, int capacity)
{
    private readonly LinkedList<HistoryNode> _nodes = [];

    internal uint Key => key;
    internal long First => _nodes.First?.Value.Value.Sequence ?? long.MaxValue;

    internal HistoryNode? Append(HistoryNode node)
    {
        if (_nodes.Count < capacity)
        {
            _nodes.AddLast(node);
            return null;
        }

        LinkedListNode<HistoryNode> index = _nodes.First!;
        HistoryNode expired = index.Value;
        _nodes.RemoveFirst();
        index.Value = node;
        _nodes.AddLast(index);
        return expired;
    }

    internal void Remove(HistoryNode node)
    {
        if (node.Value.Sequence >= First)
        {
            _nodes.Remove(node);
        }
    }
}
