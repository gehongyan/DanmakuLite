namespace DanmakuLite.ViewModels.Messages;

// 草稿只在当前会话中按房间保存，不落盘。切换账号或离开会话时清空。
internal sealed class RoomDrafts
{
    private const int Capacity = 50;
    private readonly Dictionary<(long Room, long Anchor), string> _saved = [];
    private (long Room, long Anchor) _current;
    private string? _pending;

    internal long RoomId => _current.Room;

    internal string Open(long roomId, long anchorId, string currentDraft)
    {
        if (RoomId != 0 && currentDraft.Length > 0)
        {
            _saved[_current] = currentDraft;
        }
        else
        {
            _saved.Remove(_current);
        }

        if (roomId == 0)
        {
            _saved.Clear();
        }

        while (_saved.Count > Capacity)
        {
            _saved.Remove(_saved.Keys.First());
        }

        _current = (roomId, anchorId);
        DiscardPending();
        return _saved.GetValueOrDefault(_current, "");
    }

    internal void BeginSend(string draft)
    {
        _saved.Remove(_current);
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
