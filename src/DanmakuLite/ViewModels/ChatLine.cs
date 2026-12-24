using CommunityToolkit.Mvvm.ComponentModel;

namespace DanmakuLite.ViewModels;

public sealed class ChatLine(TimelineEntry entry) : ObservableObject
{
    private string? _translation;

    public long Sequence => entry.Sequence;
    public MessageKind Kind => entry.Message.Kind;
    public string Nickname => string.IsNullOrWhiteSpace(entry.Message.Nickname) ? "匿名用户" : entry.Message.Nickname;
    public string Text => entry.Message.Text;
    public FanMedal? Medal => entry.Message.Medal;
    public IReadOnlyList<ChatEmoticon>? Emoticons => entry.Message.Emoticons;
    public string Time => entry.Message.SentAt.ToLocalTime().ToString("HH:mm ");
    public string Price => $"¥ {entry.Message.Price:0.##}";
    public string? GiftPrice => entry.Message.Price > 0 ? $"¥ {entry.Message.Price:0.###}" : null;
    public string? BoxSource => entry.Message.BoxName is { Length: > 0 } box ? $"来自 {box}" : null;
    public string? BoxPrice => entry.Message.BoxUnitPrice is > 0 and var price ? $"¥ {price:0.###}/盒" : null;
    public string Count => $"× {entry.Message.Count}";
    public string? Translation => _translation;
    public bool ShowOriginal { get; private set; }

    internal void SetTranslation(string? text, bool showOriginal = false)
    {
        ShowOriginal = showOriginal;
        SetProperty(ref _translation, text, nameof(Translation));
    }
}
