using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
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
        MessageText message = Assert.IsType<MessageText>(FindMessage(view.Feed));
        line.SetTranslation("你好", showOriginal);
        view.UpdateLayout();
        UIElement[] visuals = message.Inlines.OfType<InlineUIContainer>().Select(i => i.Child).ToArray();
        Assert.IsType<MedalBadge>(visuals[0]);
        Assert.IsType<TranslationMark>(visuals[1]);
        string[] runs = message.Inlines.OfType<Run>().Select(run => run.Text).ToArray();
        Assert.Equal("听众", runs[0]);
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
        Assert.Null(message.ToolTip);
        Assert.Equal("hello", Assert.IsType<Run>(message.Inlines.LastInline).Text);
        Assert.Single(message.Inlines.OfType<InlineUIContainer>());
    });

    private static MessageText? FindMessage(DependencyObject root)
    {
        if (root is MessageText message)
        {
            return message;
        }

        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            if (FindMessage(VisualTreeHelper.GetChild(root, i)) is { } child)
            {
                return child;
            }
        }

        return null;
    }
}
