using DanmakuLite.Desktop.Controls.Images;
using DanmakuLite.Desktop.Rendering;
using DanmakuLite.Desktop.Shell;

namespace DanmakuLite.Desktop.Views.Feed;

internal sealed class RowHost(
    ImageCache images,
    DesktopActions desktop,
    ChatViewModel model,
    Action<ChatLine> read,
    Action<ChatLine> pin)
{
    internal ImageCache Images { get; } = images;
    internal FeedTypography Font { get; private set; } = new(model, Palette.Current);
    internal MessageLayoutCache Layouts { get; } = new();
    internal bool HighContrast { get; private set; }
    internal event Action? Changed;

    internal void Apply(bool contrast)
    {
        Layouts.Clear();
        Font = new FeedTypography(model, Palette.Current);
        HighContrast = contrast;
        Changed?.Invoke();
    }

    internal void Read(ChatLine line) => read(line);
    internal void Pin(ChatLine line) => pin(line);

    internal IEnumerable<Control> Menu(ChatLine line)
    {
        foreach (Control item in desktop.MessageMenu(line.Entry.Message, model.ShowNickname))
        {
            yield return item;
        }
        if (line.CanMarkRead)
        {
            yield return Ui.Menu(line.IsMarkedRead ? "标为未读" : "标为已读", () => read(line), "\uE73E");
        }
        if (model.ShowMessagePins)
        {
            yield return Ui.Menu(line.IsPinned ? "取消置顶" : "置顶消息", () => pin(line), "\uE718");
        }
    }
}
