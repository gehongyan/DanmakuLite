using DanmakuLite.Speech;

namespace DanmakuLite.Models;

internal sealed class AppSettings
{
    public int Version { get; set; }
    public double Width { get; set; } = 336;
    public double Height { get; set; } = 448;
    public double? Left { get; set; }
    public double? Top { get; set; }
    public int Opacity { get; set; } = 80;
    public int ForegroundOpacity { get; set; } = 100;
    public bool HighContrast { get; set; }
    public WindowTheme Theme { get; set; }
    public int FontSize { get; set; } = 14;
    public bool ShowTime { get; set; }
    public bool ShowNickname { get; set; } = true;
    public bool ShowWealthLevel { get; set; }
    public bool ShowMedals { get; set; } = true;
    public bool ShowMedalLevel { get; set; } = true;
    public bool ShowGuardIcon { get; set; } = true;
    public bool ShowEmoticons { get; set; } = true;
    public bool ShowGiftIcon { get; set; } = true;
    public bool ShowGiftCount { get; set; } = true;
    public bool ShowGiftPrice { get; set; } = true;
    public bool ShowBlindBox { get; set; } = true;
    public bool ShowSuperChatLabel { get; set; } = true;
    public bool ShowSuperChatPrice { get; set; } = true;
    public bool CheckForUpdates { get; set; } = true;
    public bool MaintainPresence { get; set; }
    public Dictionary<string, bool> EventVisibility { get; set; } = new();
    public SpeechLanguage SpeechLanguage { get; set; } = SpeechLanguage.LightweightChinese;
    public string? FfmpegPath { get; set; }
    public bool OnTop { get; set; } = true;
    public string HotKey { get; set; } = "";
    public long Owner { get; set; }
    public HashSet<long> Stars { get; set; } = [];
    public List<long> Recent { get; set; } = [];
    public Dictionary<long, int> Visits { get; set; } = new();

    public bool IsEventVisible(LiveEventKind kind) =>
        EventVisibility.TryGetValue(kind.ToString(), out var show) ? show : LiveEventOptions.DefaultVisible(kind);

    public void SetEventVisible(LiveEventKind kind, bool visible)
    {
        if (visible == LiveEventOptions.DefaultVisible(kind)) EventVisibility.Remove(kind.ToString());
        else EventVisibility[kind.ToString()] = visible;
    }

    public void ResetEventVisibility() => EventVisibility.Clear();

    public void SwitchAccount(long owner)
    {
        if (Owner == owner) return;
        if (Owner != 0) MaintainPresence = false;
        Owner = owner;
        Stars.Clear();
        Recent.Clear();
        Visits.Clear();
    }

    public void Visit(long id)
    {
        Recent.Remove(id);
        Recent.Insert(0, id);
        Visits[id] = Math.Clamp(Visits.GetValueOrDefault(id), 0, 9999) + 1;
        while (Recent.Count > 50)
        {
            Visits.Remove(Recent[^1]);
            Recent.RemoveAt(Recent.Count - 1);
        }
    }
}
