namespace DanmakuLite.Shell;

internal interface IRoomPicker
{
    void SetBusy(bool busy);
    void Error(string? text, bool relogin = false);
}
