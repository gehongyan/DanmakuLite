using DanmakuLite.Desktop.Rendering;

namespace DanmakuLite.Desktop.Tests.Rendering;

[Collection(nameof(UiCollection))]
public sealed class MessageParagraphTests(UiHost ui)
{
    [Theory]
    [InlineData("聊天内容在拖动分隔条时，中文标点和灯牌也要能正确断行。")]
    [InlineData("Awesome! Super long words on several lines, 你好！\n下一行  with spaces    ")]
    [InlineData("落日 🌅  •  Hi, パーティーへようこそ 👩‍💻✨\n这是多行文字和 emoji 的组合")]
    [InlineData("新消息 Привет שלום  مرحبا بالعالم  —— 额外的长句和数字 100000")]
    public Task ChangingWidthMatchesFreshLayoutInBothDirections(string text) => ui.Run(() =>
    {
        FeedTypography font = new(new ChatViewModel(), Palette.Current);
        using MessageParagraph cached = Create();
        for (int step = 0; step <= 120; step++)
        {
            double width = 97.5 + Math.Abs(step - 60) * 3.5;
            using MessageParagraph expected = Create();
            expected.Measure(width);
            cached.Measure(width);
            Assert.Equal(expected.Width, cached.Width, 3);
            Assert.Equal(expected.Height, cached.Height, 3);
        }

        MessageParagraph Create()
        {
            MessageParagraph paragraph = new(font.Body);
            paragraph.Add(new BadgeRun(font, "主播", 12, font.Colors.OnMint, font.Colors.Mint));
            paragraph.Add("晨光  ", font.Nick);
            paragraph.Add(text);
            return paragraph;
        }
    });
}
