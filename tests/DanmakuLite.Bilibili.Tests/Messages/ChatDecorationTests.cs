using System.Text.Json;
using DanmakuLite.Bilibili.Messages;

namespace DanmakuLite.Bilibili.Tests.Messages;

public sealed class ChatDecorationTests
{
    [Theory]
    [InlineData("DANMU_MSG")]
    [InlineData("DANMU_MSG_MIRROR:4:0")]
    public void UsesWornTitleRoomRoleAndWebBubbleFromSeparateFields(string command)
    {
        LiveMessage message = Read(1, "title-1275-1", 175, "#53BAFF,#FEFEFE", cmd: command);
        Assert.Equal(new ChatDecoration(true, "title-1275-1", 175, 0x53BAFF), message.Decoration);
        Assert.Equal("测试弹幕", message.Text);
        Assert.Equal(0, message.GuardLevel);
        Assert.Equal(0, message.WealthLevel);
    }

    [Fact]
    public void MissingWornTitleAndLegacyBubbleTypeDoNotInventBadges()
    {
        Assert.Null(Read(0, "", 0, "").Decoration);
        Assert.Null(Read(false, "0", null, null).Decoration);
        Assert.Equal(new ChatDecoration(true, null), Read(true, null, -1, "blue").Decoration);
        Assert.Equal(new ChatDecoration(false, "cake-flour"), Read(0, "cake-flour", null, null).Decoration);
        Assert.Equal(new ChatDecoration(false, null, 43), Read(0, null, "43", null).Decoration);
        Assert.Equal(new ChatDecoration(false, null, 0, 0xFFAA00), Read(0, null, 0, "ffaa00").Decoration);
    }

    [Fact]
    public void PrivateProfilesAndMalformedDataCannotSelectAnotherSendersArt()
    {
        Assert.Null(Read(1, "title-1275-1", 175, "#53BAFF", hidden: true).Decoration);
        Assert.Null(Read(1, "title-1275-1", 175, "#53BAFF", uid: 0).Decoration);
        Assert.Null(Read(-1, "https://example.invalid/p.png", long.MaxValue, "#ABCDEFg").Decoration);
        Assert.Null(Read(5, new { title = "title-1-1" }, -1, "#abc").Decoration);
        Assert.Null(Read(0, new string('a', 49), -1, "#11223344").Decoration);
    }

    [Fact]
    public void SuperChatUsesOnlyTheNamedSendersBadges()
    {
        LiveMessage sc = Parse(new
        {
            cmd = "SUPER_CHAT_MESSAGE",
            data = new
            {
                id = 17,
                uid = 900,
                price = 30,
                message = "晚安",
                user_info = new { uname = "听众", manager = 1, title = "title-111-1" }
            }
        });
        Assert.Equal(new ChatDecoration(true, "title-111-1"), sc.Decoration);
    }

    private static LiveMessage Read(object admin, object? title, object? bubble, object? color,
        bool hidden = false, int uid = 18, string cmd = "DANMU_MSG")
    {
        object?[] metadata = new object?[18];
        metadata[10] = 9;
        metadata[11] = color;
        metadata[15] = new { user = new { uid, @base = new { is_mystery = hidden } } };
        metadata[17] = bubble;
        object[] sender = [uid, "听众", admin];
        object?[] titles = ["title-1-1", title];
        object?[] info = [metadata, "测试弹幕", sender, null, null, titles];
        return Parse(new { cmd, info });
    }

    private static LiveMessage Parse(object packet)
    {
        List<LiveMessage> messages = [];
        LiveMessageReader.Read(JsonSerializer.SerializeToElement(packet), DateTimeOffset.UnixEpoch, messages.Add);
        return Assert.Single(messages);
    }
}
