using System.Globalization;
using DanmakuLite.Models;
using DanmakuLite.Services.Captions;

namespace DanmakuLite.Shell;

internal sealed class WpfRoomHost(MainWindow window) : IRoomHost
{
    public IRoomPicker Rooms => window.Rooms;
    public IRoomChat Chat => window.Chat;
    public SpeechController Speech => window.Speech;
    public Screen Page => window.Page;
    public bool ClosingDown => window.ClosingDown;
    public bool IsVisible => window.IsVisible;
    public CancellationToken Lifetime => window.Lifetime;

    public void Navigate(Screen destination) => window.Navigate(destination);
    public void UpdateSpeech() => window.UpdateSpeech();
    public void ScheduleSave() => window.ScheduleSave();
    public void OpenLogin() => window.OpenLogin();
    public void SessionExpired() => window.SessionExpired();
    public void ConfirmSend(bool emoticon) => window.ConfirmSend(emoticon);
    public void Toast(string message) => window.Toast(message);

    public void ShowConnection(string label, bool connected)
    {
        window.StateLabel.Text = label;
        string color = connected ? "Mint" : "Muted";
        window.Light.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, color);
        window.StateLabel.SetResourceReference(TextBlock.ForegroundProperty, color);
    }

    public void UpdateHeader(Room? room)
    {
        window.Avatar.Url = room?.Avatar;
        window.Avatar.NameText = room?.Name;
        window.RoomName.Text = room?.Name ?? "";
        window.Number.Text = room?.RoomId.ToString(CultureInfo.InvariantCulture) ?? "";
        window.RoomDetails.SetRoom(room);
        window.RoomButton.ToolTip = window.RoomDetails.Hint("点击切换直播间，右键查看更多操作");
        window.AvatarButton.ToolTip = window.RoomDetails.Hint("点击打开直播间");
        window.StripHandle.ToolTip = window.RoomDetails.Hint("拖动移动，右键打开菜单，双击或 Esc 还原");
    }
}
