namespace DanmakuLite.Bilibili.Messages;

/// <summary>Single-room replay window, shared by the socket and the UI refresh timer.</summary>
public sealed class MessageTimeline
{
    private readonly Lock _gate = new();
    private readonly LinkedList<TimelineEntry> _rows = [];
    private readonly HashSet<string> _ids = new(StringComparer.Ordinal);
    private readonly Queue<string> _recent = new();
    private readonly string?[] _guardIcons = new string?[4];
    private readonly int _capacity;
    private long _sequence;
    private long _revision;

    public MessageTimeline(int capacity = 500)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(capacity);
        _capacity = capacity;
    }

    public long Revision => Interlocked.Read(ref _revision);

    public void Accept(LiveMessage message)
    {
        lock (_gate)
        {
            var id = message.Id;
            if (message.Kind == MessageKind.SuperChatDelete)
            {
                if (string.IsNullOrWhiteSpace(id)) return;
                Remember(id);
                for (var node = _rows.First; node != null; node = node.Next)
                {
                    if (node.Value.Message is not { Kind: MessageKind.SuperChat } sc || sc.Id != id) continue;
                    _rows.Remove(node);
                    Interlocked.Increment(ref _revision);
                    break;
                }
                return;
            }
            if (!string.IsNullOrEmpty(id) && !Remember(id)) return;
            if (message.Medal is { GuardLevel: >= 1 and <= 3 } medal)
            {
                if (medal.GuardIcon is { Length: > 0 } icon)
                    _guardIcons[medal.GuardLevel] = icon;
                else if (_guardIcons[medal.GuardLevel] is { } remembered)
                    message = message with { Medal = medal with { GuardIcon = remembered } };
            }
            _rows.AddLast(new TimelineEntry(++_sequence, message));
            if (_rows.Count > _capacity) _rows.RemoveFirst();
            Interlocked.Increment(ref _revision);
        }
    }

    public TimelineEntry[] Read(MessageKind? kind = null)
    {
        lock (_gate)
            return kind == null ? _rows.ToArray() : _rows.Where(e => e.Message.Kind == kind).ToArray();
    }

    private bool Remember(string id)
    {
        if (!_ids.Add(id)) return false;
        _recent.Enqueue(id);
        if (_recent.Count > _capacity * 4) _ids.Remove(_recent.Dequeue());
        return true;
    }
}
