using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using DanmakuLite.Bilibili.Messages;
using DanmakuLite.Controls;
using DanmakuLite.ViewModels;
using DanmakuLite.Views;

namespace DanmakuLite.Tests.Views;

[Collection(nameof(WpfCollection))]
public sealed class IncomingTranslationViewTests(WpfTestHost host)
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task TranslatedTextKeepsNameAndMedalAndOriginalIsRecoverable(bool showOriginal) => host.RunAsync(() =>
    {
        MessageTimeline timeline = new();
        timeline.Accept(new LiveMessage(MessageKind.Chat, "听众", "hello", DateTimeOffset.Now)
        {
            Medal = new FanMedal("晚风", 12)
        });
        ChatView view = new();
        view.Attach(1, timeline);
        view.Measure(new Size(240, 290));
        view.Arrange(new Rect(0, 0, 240, 290));
        view.UpdateLayout();
        ChatLine line = Assert.IsType<ChatLine>(Assert.Single(view.Feed.Items.Cast<object>()));
        ChatBody body = Assert.IsType<ChatBody>(VisualTreeProbe.Find<ChatBody>(view.Feed));
        Assert.EndsWith("hello", body.DrawnText);
        line.SetTranslation("你好", showOriginal);
        view.UpdateLayout();
        Assert.Null(body.DrawnText);
        MessageText message = Assert.IsType<MessageText>(VisualTreeProbe.Find<MessageText>(body));
        UIElement[] visuals = message.Inlines.OfType<InlineUIContainer>().Select(i => i.Child).ToArray();
        Assert.IsType<MedalBadge>(visuals[0]);
        TextBlock nickname = Assert.IsType<TextBlock>(visuals[1]);
        Assert.Equal("听众", Assert.IsType<Run>(nickname.Inlines.FirstInline).Text);
        Assert.IsType<TranslationMark>(visuals[2]);
        string[] runs = message.Inlines.OfType<Run>().Select(run => run.Text).ToArray();
        Assert.Equal("你好", runs[^1]);
        Assert.Equal(showOriginal, runs.Contains("hello"));
        Assert.Equal(showOriginal, message.Inlines.OfType<LineBreak>().Any());
        if (!showOriginal)
        {
            Assert.Equal("hello", message.ToolTip);
        }

        view.ConfigureIncomingTranslation(null, showOriginal: false);
        view.UpdateLayout();
        Assert.Null(line.Translation);
        Assert.Null(VisualTreeProbe.Find<MessageText>(body));
        Assert.Null(body.ToolTip);
        Assert.EndsWith("hello", body.DrawnText);
        Assert.NotNull(VisualTreeProbe.Find<MedalBadge>(body));
    });
}
