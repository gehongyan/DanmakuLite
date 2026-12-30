using DanmakuLite.Services.Rooms;

namespace DanmakuLite.Shell;

internal interface IRoomChat
{
    bool Sending { get; }
    string Draft { get; }

    void Attach(long room, MessageTimeline timeline, long anchorId = 0);
    void Status(bool live, bool loggedIn, string? problem = null, bool retry = true);
    void BindComposer(ComposerSession? session);
    void BeginSend(bool emoticon);
    void EndSend(bool success);
    void Compose();
}
