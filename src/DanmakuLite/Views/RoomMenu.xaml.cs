using System.Globalization;

namespace DanmakuLite.Views;

/// <summary>提供打开或复制当前直播间链接等操作。</summary>
public partial class RoomMenu
{
    private readonly Func<long?> _currentRoom;
    private readonly Action<string> _open;
    private readonly Action<string, string> _copy;

    internal RoomMenu(Func<long?> currentRoom, Action<string> open, Action<string, string> copy, Action? restore = null)
    {
        InitializeComponent();
        _currentRoom = currentRoom;
        _open = open;
        _copy = copy;
        if (restore == null)
        {
            RestoreItem.Visibility = Visibility.Collapsed;
        }
        else
        {
            RestoreItem.Click += (_, _) => restore();
        }
    }

    // 窗口切房后会复用菜单，每次操作都从当前会话取正式房间号。
    private string? RoomNumber => _currentRoom() is { } id && id > 0 ? id.ToString(CultureInfo.InvariantCulture) : null;
    private string? RoomLink => RoomNumber is { } id ? $"https://live.bilibili.com/{id}" : null;

    internal void OpenRoom()
    {
        if (RoomLink is { } link)
        {
            _open(link);
        }
    }

    private void OpenClick(object sender, RoutedEventArgs e) => OpenRoom();

    private void CopyLinkClick(object sender, RoutedEventArgs e)
    {
        if (RoomLink is { } link)
        {
            _copy(link, "已复制直播间链接");
        }
    }

    private void CopyNumberClick(object sender, RoutedEventArgs e)
    {
        if (RoomNumber is { } number)
        {
            _copy(number, "已复制房间号");
        }
    }
}
