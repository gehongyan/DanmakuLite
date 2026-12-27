using Avalonia.Input.Platform;
using DanmakuLite.ViewModels.Messages;

namespace DanmakuLite.Desktop.Shell;

internal sealed class DesktopActions(TopLevel window, Action<string> toast, bool demo = false)
{
    internal async void Copy(string text, string result = "已复制")
    {
        try
        {
            if (window.Clipboard == null)
            {
                toast("当前系统无法访问剪贴板");
                return;
            }
            await window.Clipboard.SetTextAsync(text);
            toast(result);
        }
        catch (Exception)
        {
            toast("无法复制，请稍后重试");
        }
    }

    internal async void Open(string address)
    {
        if (demo)
        {
            toast("离线演示不打开外部链接");
            return;
        }
        if (!Uri.TryCreate(address, UriKind.Absolute, out Uri? url)
            || url.Scheme != Uri.UriSchemeHttps || !url.IsDefaultPort || url.UserInfo.Length != 0
            || url.Host is not ("live.bilibili.com" or "space.bilibili.com" or "github.com" or "ffmpeg.org"))
        {
            toast("无法打开此链接");
            return;
        }

        try
        {
            if (!await window.Launcher.LaunchUriAsync(url))
            {
                toast("请检查默认浏览器设置");
            }
        }
        catch (Exception)
        {
            toast("无法打开浏览器");
        }
    }

    internal IEnumerable<Control> MessageMenu(LiveMessage message, bool names)
    {
        MessageActions data = MessageActions.For(message, names);
        if (data.Text != null)
        {
            yield return Ui.Menu("复制文本", () => Copy(data.Text, "已复制文本"), "\uE8C8");
        }
        if (data.Nickname != null)
        {
            yield return Ui.Menu("复制用户昵称", () => Copy(data.Nickname, "已复制用户昵称"), "\uE77B");
        }
        if (!demo && data.Profile != null)
        {
            yield return Ui.Menu("复制主页链接", () => Copy(data.Profile, "已复制主页链接"), "\uE71B");
            yield return Ui.Menu("打开主页", () => Open(data.Profile), "\uE8A7");
        }
    }
}
