using CommunityToolkit.Mvvm.ComponentModel;

namespace DanmakuLite.ViewModels;

public partial class ChatViewModel : ObservableObject
{
    [ObservableProperty] private string _draft = "";
    [ObservableProperty] private bool _showTime;
    [ObservableProperty] private bool _showMedals = true;
    [ObservableProperty] private bool _sending;
    [ObservableProperty] private double _textSize = 14;
    [ObservableProperty] private string _placeholder = "发条弹幕…";
}
