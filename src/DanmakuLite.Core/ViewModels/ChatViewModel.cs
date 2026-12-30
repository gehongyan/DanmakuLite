using CommunityToolkit.Mvvm.ComponentModel;
using DanmakuLite.Models;

namespace DanmakuLite.ViewModels;

/// <summary>当前房间共用的发送状态和消息显示选项。</summary>
public partial class ChatViewModel : ObservableObject
{
    /// <summary>发送框中的当前草稿。</summary>
    [ObservableProperty]
    public partial string Draft { get; set; } = "";

    /// <summary>是否显示消息时间。</summary>
    [ObservableProperty]
    public partial bool ShowTime { get; set; }

    /// <summary>是否显示发送者昵称。</summary>
    [ObservableProperty]
    public partial bool ShowNickname { get; set; } = true;

    /// <summary>是否显示用户消费等级。</summary>
    [ObservableProperty]
    public partial bool ShowWealthLevel { get; set; }

    /// <summary>是否显示粉丝团灯牌。</summary>
    [ObservableProperty]
    public partial bool ShowMedals { get; set; } = true;

    /// <summary>是否在灯牌中显示粉丝等级。</summary>
    [ObservableProperty]
    public partial bool ShowMedalLevel { get; set; } = true;

    /// <summary>是否显示大航海身份图标。</summary>
    [ObservableProperty]
    public partial bool ShowGuardIcon { get; set; } = true;

    /// <summary>是否显示房管标记。</summary>
    [ObservableProperty]
    public partial bool ShowRoomAdmin { get; set; } = true;

    /// <summary>是否显示头衔标志。</summary>
    [ObservableProperty]
    public partial bool ShowUserTitle { get; set; } = true;

    /// <summary>是否显示特殊底纹。</summary>
    [ObservableProperty]
    public partial bool ShowChatBubble { get; set; } = true;

    /// <summary>是否以图片显示弹幕表情。</summary>
    [ObservableProperty]
    public partial bool ShowEmoticons { get; set; } = true;

    /// <summary>是否显示礼物图标。</summary>
    [ObservableProperty]
    public partial bool ShowGiftIcon { get; set; } = true;

    /// <summary>是否显示礼物数量。</summary>
    [ObservableProperty]
    public partial bool ShowGiftCount { get; set; } = true;

    /// <summary>是否显示礼物标价。</summary>
    [ObservableProperty]
    public partial bool ShowGiftPrice { get; set; } = true;

    /// <summary>是否显示盲盒来源。</summary>
    [ObservableProperty]
    public partial bool ShowBlindBox { get; set; } = true;

    /// <summary>是否显示醒目留言的 SC 标签。</summary>
    [ObservableProperty]
    public partial bool ShowSuperChatLabel { get; set; } = true;

    /// <summary>是否显示醒目留言金额。</summary>
    [ObservableProperty]
    public partial bool ShowSuperChatPrice { get; set; } = true;

    /// <summary>是否允许在消息列表中置顶记录。</summary>
    [ObservableProperty]
    public partial bool ShowMessagePins { get; set; }

    /// <summary>当前房间是否有尚未完成的发言请求。</summary>
    [ObservableProperty]
    public partial bool Sending { get; set; }

    /// <summary>结合紧凑模式计算的消息字号。</summary>
    [ObservableProperty]
    public partial double TextSize { get; set; } = 14;

    /// <summary>发送框为空时显示的提示。</summary>
    [ObservableProperty]
    public partial string Placeholder { get; set; } = "发条弹幕…";

    internal void ApplyDisplay(AppSettings settings, bool compact)
    {
        ShowMessagePins = settings.ShowMessagePins;
        ShowTime = settings.ShowTime;
        ShowNickname = settings.ShowNickname;
        ShowWealthLevel = settings.ShowWealthLevel;
        ShowMedals = settings.ShowMedals;
        ShowMedalLevel = settings.ShowMedalLevel;
        ShowRoomAdmin = settings.ShowRoomAdmin;
        ShowUserTitle = settings.ShowUserTitle;
        ShowChatBubble = settings.ShowChatBubble;
        ShowGuardIcon = settings.ShowGuardIcon;
        ShowEmoticons = settings.ShowEmoticons;
        ShowGiftIcon = settings.ShowGiftIcon;
        ShowGiftCount = settings.ShowGiftCount;
        ShowGiftPrice = settings.ShowGiftPrice;
        ShowBlindBox = settings.ShowBlindBox;
        ShowSuperChatLabel = settings.ShowSuperChatLabel;
        ShowSuperChatPrice = settings.ShowSuperChatPrice;
        TextSize = settings.FontSize - (compact ? 1 : 0);
    }
}
