using CommunityToolkit.Mvvm.ComponentModel;
using DanmakuLite.Models;

namespace DanmakuLite.ViewModels;

public partial class ChatViewModel : ObservableObject
{
    [ObservableProperty] private string _draft = "";
    [ObservableProperty] private bool _showTime;
    [ObservableProperty] private bool _showNickname = true;
    [ObservableProperty] private bool _showWealthLevel;
    [ObservableProperty] private bool _showMedals = true;
    [ObservableProperty] private bool _showMedalLevel = true;
    [ObservableProperty] private bool _showGuardIcon = true;
    [ObservableProperty] private bool _showEmoticons = true;
    [ObservableProperty] private bool _showGiftIcon = true;
    [ObservableProperty] private bool _showGiftCount = true;
    [ObservableProperty] private bool _showGiftPrice = true;
    [ObservableProperty] private bool _showBlindBox = true;
    [ObservableProperty] private bool _showSuperChatLabel = true;
    [ObservableProperty] private bool _showSuperChatPrice = true;
    [ObservableProperty] private bool _showMessagePins;
    [ObservableProperty] private bool _sending;
    [ObservableProperty] private double _textSize = 14;
    [ObservableProperty] private string _placeholder = "发条弹幕…";

    internal void ApplyDisplay(AppSettings settings, bool compact)
    {
        ShowMessagePins = settings.ShowMessagePins;
        ShowTime = settings.ShowTime;
        ShowNickname = settings.ShowNickname;
        ShowWealthLevel = settings.ShowWealthLevel;
        ShowMedals = settings.ShowMedals;
        ShowMedalLevel = settings.ShowMedalLevel;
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
