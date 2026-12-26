namespace DanmakuLite.Bilibili.Messages;

internal sealed class EntranceTracker(TimeProvider clock)
{
    private const int UserLimit = 2_000;
    private static readonly TimeSpan PairWindow = TimeSpan.FromSeconds(2);
    private readonly Dictionary<long, (LiveEventKind Kind, DateTimeOffset Sent, long Received)> _users = [];
    private readonly Queue<long> _order = new();
    private bool _bothEnabled = true;
    private LiveMessage? _latest;
    private long _received;

    public LiveMessage? Recent(TimeSpan lifetime) =>
        _latest != null && clock.GetElapsedTime(_received) < lifetime ? _latest : null;

    public void SetVisibleEvents(HashSet<LiveEventKind> visible)
    {
        if (_latest?.Event is { } kind && !visible.Contains(kind)) _latest = null;
        _bothEnabled = visible.Contains(LiveEventKind.Enter) && visible.Contains(LiveEventKind.EntryEffect);
        if (!_bothEnabled)
        {
            _users.Clear();
            _order.Clear();
        }
    }

    public void Clear()
    {
        _latest = null;
        _users.Clear();
        _order.Clear();
    }

    public bool Accept(LiveMessage message)
    {
        long received = clock.GetTimestamp();
        long uid = message.UserId;
        if (_bothEnabled && uid > 0)
        {
            // 同次进场可能同时推送普通和特效两条消息，保留先到的一条。
            if (_users.TryGetValue(uid, out var prior))
            {
                if (prior.Kind != message.Event && (prior.Sent - message.SentAt).Duration() <= PairWindow
                    && clock.GetElapsedTime(prior.Received, received) <= PairWindow) return false;
            }
            else
            {
                if (_order.Count == UserLimit) _users.Remove(_order.Dequeue());
                _order.Enqueue(uid);
            }
            _users[uid] = (message.Event!.Value, message.SentAt, received);
        }

        _latest = message;
        _received = received;
        return true;
    }
}
