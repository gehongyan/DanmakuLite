using System.Windows;
using System.Windows.Controls;
using DanmakuLite.Bilibili.Messages;
using DanmakuLite.ViewModels;
using DanmakuLite.Views.Messages;

namespace DanmakuLite.Tests.Views;

[Collection(nameof(WpfCollection))]
public sealed class MessageMenuTests(WpfTestHost host)
{
    private const string Profile = "https://space.bilibili.com/987654321012";

    private static LiveMessage Message(MessageKind kind) =>
        new(kind, "小夏", "晚上好 [挥手]！\nHello 👋", DateTimeOffset.UnixEpoch, UserId: 987654321012);

    private static MessageMenu Observe(List<(string Text, string Hint)> copied, List<string> opened)
    {
        MessageMenu menu = new(new ChatViewModel());
        menu.CopyRequested += (text, hint) => copied.Add((text, hint));
        menu.OpenRequested += opened.Add;
        return menu;
    }

    private static void CheckAndClick(MessageMenu menu, params string[] visible)
    {
        foreach (string label in new[] { "复制文本", "复制用户昵称", "复制主页链接", "打开主页" })
        {
            MenuItem item = Assert.Single(menu.Items.OfType<MenuItem>(), option => Equals(option.Header, label));
            Assert.Equal(visible.Contains(label) ? Visibility.Visible : Visibility.Collapsed, item.Visibility);
            if (visible.Contains(label))
            {
                Assert.True(item.IsEnabled);
            }
            // 主动触发隐藏项，验证失效的命令也不会泄露上一条消息的内容或身份。
            item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        }
    }

    [Theory]
    [InlineData(MessageKind.Chat)]
    [InlineData(MessageKind.SuperChat)]
    public Task ChatAndSuperChatUseOriginalTextAndThePreparedSender(MessageKind kind) => host.RunAsync(() =>
    {
        List<(string Text, string Hint)> copied = [];
        List<string> opened = [];
        MessageMenu menu = Observe(copied, opened);
        LiveMessage message = Message(kind) with { Price = 30 };
        Assert.True(menu.Prepare(message, true));
        menu.DataContext = message with { Nickname = "小雨", UserId = 42, Text = "下一条" };
        CheckAndClick(menu, "复制文本", "复制用户昵称", "复制主页链接", "打开主页");
        Assert.Equal([(message.Text, "已复制文本"), ("小夏", "已复制用户昵称"), (Profile, "已复制主页链接")], copied);
        Assert.Equal(Profile, Assert.Single(opened));
    });

    [Theory]
    [InlineData(MessageKind.Gift)]
    [InlineData(MessageKind.Interaction)]
    public Task GiftAndInteractionOfferSenderActionsWithoutCopyingGeneratedText(MessageKind kind) => host.RunAsync(() =>
    {
        List<(string Text, string Hint)> copied = [];
        List<string> opened = [];
        MessageMenu menu = Observe(copied, opened);
        Assert.True(menu.Prepare(Message(MessageKind.Chat), true));
        LiveMessage message = kind == MessageKind.Gift ? Message(kind) with { Text = "小花花" }
            : Message(kind) with { Event = LiveEventKind.Share, Text = "分享了直播间" };
        Assert.True(menu.Prepare(message, true));
        CheckAndClick(menu, "复制用户昵称", "复制主页链接", "打开主页");
        Assert.Equal([("小夏", "已复制用户昵称"), (Profile, "已复制主页链接")], copied);
        Assert.Equal(Profile, Assert.Single(opened));
    });

    [Fact]
    public Task NicknameAndProfileDependOnSeparatePublicFields() => host.RunAsync(() =>
    {
        List<(string Text, string Hint)> copied = [];
        List<string> opened = [];
        MessageMenu menu = Observe(copied, opened);
        LiveMessage entrance = Message(MessageKind.Interaction) with { Event = LiveEventKind.Enter, Text = "进入了直播间" };
        Assert.True(menu.Prepare(entrance with { Nickname = "" }, true));
        CheckAndClick(menu, "复制主页链接", "打开主页");
        Assert.True(menu.Prepare(entrance with { UserId = 0 }, true));
        CheckAndClick(menu, "复制用户昵称");
        Assert.False(menu.Prepare(entrance with { Nickname = "", UserId = -1 }, true));
        CheckAndClick(menu);
        Assert.Equal([(Profile, "已复制主页链接"), ("小夏", "已复制用户昵称")], copied);
        Assert.Equal(Profile, Assert.Single(opened));
    });

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public Task HiddenSendersRetainOnlyPublicMessageText(bool anonymous, bool showNickname) => host.RunAsync(() =>
    {
        List<(string Text, string Hint)> copied = [];
        List<string> opened = [];
        MessageMenu menu = Observe(copied, opened);
        Assert.True(menu.Prepare(Message(MessageKind.Chat), true));
        LiveMessage chat = Message(MessageKind.SuperChat) with { IsAnonymous = anonymous };
        Assert.True(menu.Prepare(chat, showNickname));
        CheckAndClick(menu, "复制文本");
        Assert.False(menu.Prepare(Message(MessageKind.Gift) with { IsAnonymous = anonymous }, showNickname));
        CheckAndClick(menu);
        Assert.Equal((chat.Text, "已复制文本"), Assert.Single(copied));
        Assert.Empty(opened);
    });

    [Fact]
    public Task HidingNamesUsesRedactedTextAndDismissingClearsEvenThatText() => host.RunAsync(() =>
    {
        List<(string Text, string Hint)> copied = [];
        List<string> opened = [];
        MessageMenu menu = Observe(copied, opened);
        LiveMessage chat = Message(MessageKind.Chat) with { Text = "回复小雨：晚上好", TextWithoutNames = "晚上好" };
        Assert.True(menu.Prepare(chat, false));
        CheckAndClick(menu, "复制文本");
        Assert.Equal(("晚上好", "已复制文本"), Assert.Single(copied));
        menu.Dismiss();
        CheckAndClick(menu);
        Assert.Single(copied);
        Assert.Empty(opened);
    });

    [Fact]
    public Task MissingMessagesAndRoomNoticesClearThePreviousSnapshot() => host.RunAsync(() =>
    {
        List<(string Text, string Hint)> copied = [];
        List<string> opened = [];
        MessageMenu menu = Observe(copied, opened);
        LiveMessage notice = new(MessageKind.Interaction, "", "直播已结束", DateTimeOffset.UnixEpoch)
        { Event = LiveEventKind.LiveEnd };
        foreach (LiveMessage? next in new[] { null, notice })
        {
            Assert.True(menu.Prepare(Message(MessageKind.Chat), true));
            Assert.False(menu.Prepare(next, true));
            CheckAndClick(menu);
        }
        Assert.Empty(copied);
        Assert.Empty(opened);
    });
}
