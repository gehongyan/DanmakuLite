using System.Windows;
using System.Windows.Automation.Peers;
using DanmakuLite.Bilibili.Messages;
using DanmakuLite.Models;
using DanmakuLite.Models.Settings;
using DanmakuLite.Views;

namespace DanmakuLite.Tests.Views;

[Collection(nameof(WpfCollection))]
public sealed class MessageAccessibilityTests(WpfTestHost host)
{
    [Fact]
    public Task ReaderGetsOneDescriptionPerMessageWithoutDecorativeChildren() => host.RunAsync(() =>
    {
        AppSettings settings = new() { ShowWealthLevel = true, ShowMessagePins = false };
        ChatView view = new();
        view.Configure(settings, compact: false);
        MessageTimeline timeline = new();
        timeline.Accept(new LiveMessage(MessageKind.Chat, "模拟昵称", "晚上好", DateTimeOffset.UnixEpoch)
        {
            Medal = new FanMedal("星光", 16, 3),
            WealthLevel = 12
        });
        view.Attach(101, timeline);
        AutomationPeer row = SingleRow(view);
        Assert.Contains("模拟昵称", row.GetName());
        Assert.Contains("星光", row.GetName());
        Assert.Contains("舰长", row.GetName());
        Assert.Contains("晚上好", row.GetName());
        Assert.Contains("消费等级 12", row.GetName());
        Assert.Empty(row.GetChildren() ?? []);

        settings.ShowNickname = settings.ShowMedals = settings.ShowWealthLevel = false;
        view.Configure(settings, compact: false);
        Assert.Equal("晚上好", row.GetName());
    });

    [Fact]
    public Task ReaderCanStillInvokeReadAndPinAndRespectsPriceSettings() => host.RunAsync(() =>
    {
        AppSettings settings = new() { ShowMessagePins = true, ShowGiftCount = true, ShowGiftPrice = true };
        settings.SetReadMode(LiveEventKind.Gift, ReadMode.Manual);
        ChatView view = new();
        view.Configure(settings, compact: false);
        MessageTimeline timeline = new();
        timeline.Accept(new LiveMessage(MessageKind.Gift, "星光", "鲜花", DateTimeOffset.UnixEpoch, Count: 3, Price: 6));
        view.Attach(101, timeline);
        AutomationPeer row = SingleRow(view);
        Assert.Contains("鲜花", row.GetName());
        Assert.Contains("× 3", row.GetName());
        Assert.Contains("¥ 6", row.GetName());
        List<AutomationPeer> buttons = row.GetChildren();
        Assert.Contains(buttons, peer => peer.GetName() == "标为已读");
        Assert.Contains(buttons, peer => peer.GetName() == "置顶这条消息");
        Assert.All(buttons, peer => Assert.NotNull(peer.GetPattern(PatternInterface.Invoke)));
        settings.ShowGiftCount = settings.ShowGiftPrice = false;
        view.Configure(settings, compact: false);
        Assert.DoesNotContain("¥", row.GetName());
        Assert.DoesNotContain("×", row.GetName());
    });

    private static AutomationPeer SingleRow(ChatView view)
    {
        view.Measure(new Size(400, 480));
        view.Arrange(new Rect(0, 0, 400, 480));
        view.UpdateLayout();
        AutomationPeer list = UIElementAutomationPeer.CreatePeerForElement(view.Feed);
        return Assert.Single(list.GetChildren(),
            peer => peer.GetAutomationControlType() == AutomationControlType.ListItem);
    }
}
