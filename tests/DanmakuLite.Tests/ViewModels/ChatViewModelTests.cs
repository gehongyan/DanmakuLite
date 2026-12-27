using System.Reflection;
using DanmakuLite.ViewModels;

namespace DanmakuLite.Tests.ViewModels;

public sealed class ChatViewModelTests
{
    [Theory]
    [InlineData(nameof(ChatViewModel.Draft), "", "测试文字")]
    [InlineData(nameof(ChatViewModel.ShowTime), false, true)]
    [InlineData(nameof(ChatViewModel.ShowNickname), true, false)]
    [InlineData(nameof(ChatViewModel.ShowWealthLevel), false, true)]
    [InlineData(nameof(ChatViewModel.ShowMedals), true, false)]
    [InlineData(nameof(ChatViewModel.ShowMedalLevel), true, false)]
    [InlineData(nameof(ChatViewModel.ShowGuardIcon), true, false)]
    [InlineData(nameof(ChatViewModel.ShowEmoticons), true, false)]
    [InlineData(nameof(ChatViewModel.ShowGiftIcon), true, false)]
    [InlineData(nameof(ChatViewModel.ShowGiftCount), true, false)]
    [InlineData(nameof(ChatViewModel.ShowGiftPrice), true, false)]
    [InlineData(nameof(ChatViewModel.ShowBlindBox), true, false)]
    [InlineData(nameof(ChatViewModel.ShowSuperChatLabel), true, false)]
    [InlineData(nameof(ChatViewModel.ShowSuperChatPrice), true, false)]
    [InlineData(nameof(ChatViewModel.ShowMessagePins), false, true)]
    [InlineData(nameof(ChatViewModel.Sending), false, true)]
    [InlineData(nameof(ChatViewModel.TextSize), 14d, 16d)]
    [InlineData(nameof(ChatViewModel.Placeholder), "发条弹幕…", "测试文字")]
    public void ObservablePropertiesKeepDefaultsAndNotifyOnlyWhenChanged(string name, object initial, object next)
    {
        ChatViewModel model = new();
        PropertyInfo? property = typeof(ChatViewModel).GetProperty(name);
        Assert.NotNull(property);
        List<(string? Name, object? Value)> changes = [];
        model.PropertyChanging += (_, e) => changes.Add((e.PropertyName, property.GetValue(model)));
        model.PropertyChanged += (_, e) => changes.Add((e.PropertyName, property.GetValue(model)));

        Assert.Equal(initial, property.GetValue(model));
        property.SetValue(model, initial);
        property.SetValue(model, next);
        property.SetValue(model, next);

        Assert.Equal([(name, initial), (name, next)], changes);
    }
}
