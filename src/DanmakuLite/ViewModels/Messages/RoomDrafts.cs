namespace DanmakuLite.ViewModels.Messages;

// 草稿只在当前会话中按房间保存，不落盘。切换账号或离开会话时清空。
internal sealed class RoomDrafts
{
    private const int Capacity = 50;
    private readonly Dictionary<long, string> _saved = [];
    private string? _pending;

    internal long RoomId { get; private set; }

    internal string Open(long roomId, string currentDraft)
    {
        if (RoomId != 0 && currentDraft.Length > 0)
            _saved[RoomId] = currentDraft;
        else
            _saved.Remove(RoomId);

        if (roomId == 0) _saved.Clear();
        while (_saved.Count > Capacity) _saved.Remove(_saved.Keys.First());

        RoomId = roomId;
        DiscardPending();
        return _saved.GetValueOrDefault(roomId, "");
    }

    internal void BeginSend(string draft)
    {
        _saved.Remove(RoomId);
        _pending = draft;
    }

    internal void DiscardPending() => _pending = null;

    internal string? EndSend(bool success)
    {
        string? restore = success ? null : _pending;
        DiscardPending();
        return restore;
    }
}
