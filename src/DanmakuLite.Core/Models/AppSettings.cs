using System.Text.Json.Serialization;
using DanmakuLite.Models.Layout;
using DanmakuLite.Models.Settings;
using DanmakuLite.Speech;
using DanmakuLite.Updates;
using static DanmakuLite.Models.Settings.DisplayPreset;

namespace DanmakuLite.Models;

internal sealed class AppSettings
{
    internal const double DefaultWidth = 336;
    internal const double DefaultHeight = 448;

    private static readonly LiveEventKind[] EventKinds = Enum.GetValues<LiveEventKind>();
    private DisplayPreset _active = Create(Viewer);

    public int Version { get; set; }

    // 窗口外观和账号信息独立于模式。
    public double? Left { get; set; }
    public double? Top { get; set; }
    public double Width { get; set; } = DefaultWidth;
    public double Height { get; set; } = DefaultHeight;
    // 0 表示按窗口可用空间自动安排字幕历史。
    public double CaptionHistoryHeight { get; set; }
    public double MiniCaptionHistoryHeight { get; set; }
    public bool OnTop { get; set; } = true;
    public int Opacity { get; set; } = 80;
    public int ForegroundOpacity { get; set; } = 100;
    public bool HighContrast { get; set; }
    public AnimationMode AnimationMode { get; set; } = AnimationMode.Automatic;
    public WindowTheme Theme { get; set; }
    public ThemeColors DarkColors { get; set; } = ThemeColors.Default;
    public ThemeColors LightColors { get; set; } = ThemeColors.Default;
    public int FontSize { get; set; } = 14;

    public int HistoryLimit
    {
        get;
        set => field = HistoryLimits.Choices.Contains(value) ? value : HistoryLimits.Default;
    } = HistoryLimits.Default;

    public int HistoryMinimum
    {
        get;
        set => field = HistoryLimits.Minimums.Contains(value) ? value : 50;
    } = 50;

    public int MessageRateSeconds
    {
        get;
        set => field = MessageRateWindow.Choices.Contains(value) ? value : MessageRateWindow.Default;
    } = MessageRateWindow.Default;

    public bool CheckForUpdates { get; set; } = true;
    public UpdateSource UpdateSource { get; set; } = UpdateSource.GitHub;
    // 旧版在线开关沿用为观众的选择。重置模式只恢复当前模式的在线开关。
    [JsonInclude, JsonPropertyName(nameof(MaintainPresence))]
    private bool ViewerMaintainPresence { get; set; } = true;
    [JsonInclude] internal bool StreamerMaintainPresence { get; set; }
    [JsonIgnore]
    public bool MaintainPresence
    {
        get => CurrentPreset == Streamer ? StreamerMaintainPresence : ViewerMaintainPresence;
        set
        {
            if (CurrentPreset == Streamer)
            {
                StreamerMaintainPresence = value;
            }
            else
            {
                ViewerMaintainPresence = value;
            }
        }
    }

    public SpeechLanguage SpeechLanguage { get; set; } = SpeechLanguage.LightweightChinese;
    public string? FfmpegPath { get; set; }
    public string HotKey { get; set; } = "";
    public long Owner { get; set; }
    public HashSet<long> Stars { get; set; } = [];
    public List<long> Recent { get; set; } = [];
    public Dictionary<long, int> Visits { get; set; } = new();

    // 当前模式的数据保存在顶层，另一模式的设置随切换交换。
    [JsonInclude] public string CurrentPreset { get; private set; } = Viewer;
    [JsonIgnore] public string AlternatePreset => CurrentPreset == Viewer ? Streamer : Viewer;
    [JsonInclude] internal DisplayPreset? AlternateLayout { get; private set; }

    public bool ShowComposer { get => _active.ShowComposer; set => _active.ShowComposer = value; }
    public ComposerOptions Composer { get => _active.Composer; set => _active.Composer = value; }
    public bool ShowMessagePins { get => _active.ShowMessagePins; set => _active.ShowMessagePins = value; }
    public ChatLayout ChatLayout { get => _active.ChatLayout; set => _active.ChatLayout = value; }
    public ToolbarItem[] Toolbar { get => _active.Toolbar; set => _active.Toolbar = value; }
    [JsonIgnore] public ToolbarItem[] DefaultToolbar => ToolbarItem.Defaults(CurrentPreset);

    public bool ShowTime { get => _active.ShowTime; set => _active.ShowTime = value; }
    public bool ShowNickname { get => _active.ShowNickname; set => _active.ShowNickname = value; }
    public bool ShowWealthLevel { get => _active.ShowWealthLevel; set => _active.ShowWealthLevel = value; }
    public bool ShowMedals { get => _active.ShowMedals; set => _active.ShowMedals = value; }
    public bool ShowMedalLevel { get => _active.ShowMedalLevel; set => _active.ShowMedalLevel = value; }
    public bool ShowGuardIcon { get => _active.ShowGuardIcon; set => _active.ShowGuardIcon = value; }
    public bool ShowRoomAdmin { get => _active.ShowRoomAdmin; set => _active.ShowRoomAdmin = value; }
    public bool ShowUserTitle { get => _active.ShowUserTitle; set => _active.ShowUserTitle = value; }
    public bool ShowChatBubble { get => _active.ShowChatBubble; set => _active.ShowChatBubble = value; }
    public bool ShowEmoticons { get => _active.ShowEmoticons; set => _active.ShowEmoticons = value; }
    public bool ShowGiftIcon { get => _active.ShowGiftIcon; set => _active.ShowGiftIcon = value; }
    public bool ShowGiftCount { get => _active.ShowGiftCount; set => _active.ShowGiftCount = value; }
    public bool ShowGiftPrice { get => _active.ShowGiftPrice; set => _active.ShowGiftPrice = value; }
    public bool ShowBlindBox { get => _active.ShowBlindBox; set => _active.ShowBlindBox = value; }
    public bool ShowSuperChatLabel { get => _active.ShowSuperChatLabel; set => _active.ShowSuperChatLabel = value; }
    public bool ShowSuperChatPrice { get => _active.ShowSuperChatPrice; set => _active.ShowSuperChatPrice = value; }

    public bool OnlyUnread { get => _active.OnlyUnread; set => _active.OnlyUnread = value; }
    [JsonIgnore]
    public bool CanFilterUnread
    {
        get
        {
            foreach (LiveEventKind kind in EventKinds)
            {
                if (GetReadMode(kind) != ReadMode.Silent && IsEventVisible(kind))
                {
                    return true;
                }
            }

            return false;
        }
    }

    public bool KeepImportantUnread { get => _active.KeepImportantUnread; set => _active.KeepImportantUnread = value; }
    public Dictionary<LiveEventKind, ReadMode> EventReadModes
    {
        get => _active.EventReadModes; set =>
        _active.EventReadModes = value;
    }
    public Dictionary<string, bool> EventVisibility
    {
        get => _active.EventVisibility; set =>
        _active.EventVisibility = value;
    }

    public void SwitchPreset(string name)
    {
        if (name == CurrentPreset)
        {
            return;
        }

        if (name is not (Viewer or Streamer))
        {
            throw new ArgumentException("模式不存在。", nameof(name));
        }

        (_active, AlternateLayout) = (AlternateLayout ?? Create(name), _active);
        CurrentPreset = name;
    }

    public void ResetPreset()
    {
        _active = Create(CurrentPreset);
        MaintainPresence = CurrentPreset == Viewer;
    }

    public bool IsEventVisible(LiveEventKind kind) =>
        LiveEventOptions.IsConfigurable(kind)
        && (EventVisibility.TryGetValue(kind.ToString(), out bool show)
            ? show
            : LiveEventOptions.DefaultVisible(kind, CurrentPreset));

    public void SetEventVisible(LiveEventKind kind, bool visible)
    {
        if (!LiveEventOptions.IsConfigurable(kind))
        {
            return;
        }

        if (visible == LiveEventOptions.DefaultVisible(kind, CurrentPreset))
        {
            EventVisibility.Remove(kind.ToString());
        }
        else
        {
            EventVisibility[kind.ToString()] = visible;
        }
    }

    public void ResetEventVisibility() => EventVisibility.Clear();

    public ReadMode GetReadMode(LiveEventKind kind) =>
        EventReadModes.TryGetValue(kind, out ReadMode selected) && LiveEventOptions.HasReadMode(kind)
            ? selected : DefaultReadMode(kind);

    public ReadMode DefaultReadMode(LiveEventKind kind) => LiveEventOptions.DefaultReadMode(kind, CurrentPreset);

    public void SetReadMode(LiveEventKind kind, ReadMode? mode)
    {
        if (mode is { } selected && Enum.IsDefined(selected) && LiveEventOptions.HasReadMode(kind))
        {
            EventReadModes[kind] = selected;
        }
        else
        {
            EventReadModes.Remove(kind);
        }
    }

    public void SwitchAccount(long owner)
    {
        if (Owner == owner)
        {
            return;
        }

        if (Owner != 0)
        {
            ViewerMaintainPresence = true;
            StreamerMaintainPresence = false;
        }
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
