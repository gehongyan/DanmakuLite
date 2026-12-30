using DanmakuLite.Models.Layout;
namespace DanmakuLite.Models.Settings;

// 模式包含布局、快捷按钮、订阅、消息显示和未读设置。
internal sealed record DisplayPreset
{
    internal const string Viewer = "观众";
    internal const string Streamer = "主播";

    public bool ShowComposer { get; set; } = true;
    public ComposerOptions Composer { get; set; } = new();
    public bool ShowMessagePins { get; set; }
    public ChatLayout ChatLayout { get; set; } = new() { Columns = 1 };
    public ToolbarItem[] Toolbar { get; set; } = ToolbarItem.Defaults(Viewer);

    public bool ShowTime { get; set; }
    public bool ShowNickname { get; set; } = true;
    public bool ShowWealthLevel { get; set; } = true;
    public bool ShowMedals { get; set; } = true;
    public bool ShowMedalLevel { get; set; } = true;
    public bool ShowGuardIcon { get; set; } = true;
    public bool ShowRoomAdmin { get; set; } = true;
    public bool ShowUserTitle { get; set; } = true;
    public bool ShowChatBubble { get; set; } = true;
    public bool ShowEmoticons { get; set; } = true;
    public bool ShowGiftIcon { get; set; } = true;
    public bool ShowGiftCount { get; set; } = true;
    public bool ShowGiftPrice { get; set; } = true;
    public bool ShowBlindBox { get; set; } = true;
    public bool ShowSuperChatLabel { get; set; } = true;
    public bool ShowSuperChatPrice { get; set; } = true;

    public bool OnlyUnread { get; set; }
    public bool KeepImportantUnread { get; set; }
    public Dictionary<LiveEventKind, ReadMode> EventReadModes { get; set; } = [];
    public Dictionary<string, bool> EventVisibility { get; set; } = [];

    internal static DisplayPreset Create(string name) => name switch
    {
        Viewer => new(),
        Streamer => new()
        {
            ShowMessagePins = true,
            ChatLayout = new ChatLayout { Columns = 2 },
            Toolbar = ToolbarItem.Defaults(Streamer)
        },
        _ => throw new ArgumentException("预设不存在。")
    };
}
