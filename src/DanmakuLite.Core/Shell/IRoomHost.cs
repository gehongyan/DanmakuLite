using DanmakuLite.Models;
using DanmakuLite.Services.Captions;

namespace DanmakuLite.Shell;

// 窗口只负责表现和导航。选房、连接切换、重试与登录时序均由 RoomCoordinator 处理。
internal interface IRoomHost
{
    IRoomPicker Rooms { get; }
    IRoomChat Chat { get; }
    SpeechController Speech { get; }
    Screen Page { get; }
    bool ClosingDown { get; }
    bool IsVisible { get; }
    CancellationToken Lifetime { get; }

    void Navigate(Screen destination);
    void UpdateHeader(Room? room);
    void ShowConnection(string label, bool connected);
    void UpdateSpeech();
    void ScheduleSave();
    void OpenLogin();
    void SessionExpired();
    void ConfirmSend(bool emoticon);
    void Toast(string message);
}
