namespace DanmakuLite.Desktop.Rendering;

// 仅收回已离开可视区的排版结果。取出后由一个容器独占，多个面板可在不同宽度展示同一条消息。
internal sealed class MessageLayoutCache
{
    internal const int Capacity = 64;
    private readonly Dictionary<ChatLine, LinkedListNode<MessageDocument>> _entries = [];
    private readonly LinkedList<MessageDocument> _recency = new();

    internal int Count => _entries.Count;

    internal MessageDocument? Take(ChatLine line, Action repaint)
    {
        if (!_entries.Remove(line, out LinkedListNode<MessageDocument>? node))
        {
            return null;
        }
        _recency.Remove(node);
        if (line.Translation == null)
        {
            node.Value.SetRepaint(repaint);
            return node.Value;
        }

        node.Value.Dispose();
        return null;
    }

    internal void Return(MessageDocument document)
    {
        ChatLine line = document.Line;
        // 图片请求和重绘回调随可见行释放。译文、长文本和同一消息的额外副本不驻留。
        if (!document.Reusable || line.Translation != null || _entries.ContainsKey(line))
        {
            document.Dispose();
            return;
        }

        document.SetRepaint(null);
        if (_recency.Count == Capacity)
        {
            LinkedListNode<MessageDocument> node = _recency.Last!;
            _entries.Remove(node.Value.Line);
            node.Value.Dispose();
            _recency.RemoveLast();
            node.Value = document;
            _recency.AddFirst(node);
            _entries.Add(line, node);
        }
        else
        {
            _entries.Add(line, _recency.AddFirst(document));
        }
    }

    internal void Clear()
    {
        foreach (MessageDocument document in _recency)
        {
            document.Dispose();
        }
        _recency.Clear();
        _entries.Clear();
    }
}
