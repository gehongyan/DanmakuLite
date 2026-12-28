using DanmakuLite.Desktop.Shell;
using DanmakuLite.Desktop.Views.Feed;
using DanmakuLite.Desktop.Views.Tools;
using DanmakuLite.Desktop.Views.Workspace;
using DanmakuLite.Models.Layout;
using DanmakuLite.Services.Captions;

namespace DanmakuLite.Desktop.Tests.Workspace;

[Collection(nameof(UiCollection))]
public sealed class WorkspaceTests(UiHost ui)
{
    [Fact]
    public Task ReflowFiltersAndDockingPreserveSharedReadState() => ui.RunAsync(async () =>
    {
        using ClientContext context = new(true, 1024, 800, play: false);
        Window owner = new() { Width = 812, Height = 440, Background = Palette.Current.Surface };
        Palette.SetTextRendering(owner);
        List<string> notices = [];
        DesktopActions desktop = new(owner, notices.Add);
        SpeechController speech = new(() => false, (_, _) => Task.CompletedTask, (_, _, _) => Task.CompletedTask);
        FeedController feed = new(context, desktop, notices.Add);
        RoomTools tools = new(context, desktop, speech, () => { });
        ChatWorkspace workspace = new(owner, context.Settings, feed, tools, notices.Add);
        AppSettings settings = context.Settings;
        void Apply()
        {
            feed.Configure(false);
            workspace.Configure(false);
        }
        async Task Flush()
        {
            owner.UpdateLayout();
            await Dispatcher.UIThread.InvokeAsync(static () => { }, DispatcherPriority.Background);
            owner.UpdateLayout();
        }
        workspace.SettingsEdited += Apply;
        owner.Content = workspace;
        try
        {
            Apply();
            owner.Show();
            workspace.Show(true);
            feed.SetLive(true);
            MessageTimeline timeline = new();
            feed.Attach(timeline, SampleRoom.First);
            for (int i = 0; i < 48; i++)
            {
                timeline.Accept(SampleMessages.At(i));
            }
            timeline.Accept(new LiveMessage(MessageKind.Chat, "听众", "[花]", DateTimeOffset.UtcNow, "guard-emote")
            {
                Event = LiveEventKind.GuardEmoticonChat
            });
            feed.Tick();
            await Flush();
            Assert.True(workspace.Split);
            Assert.Equal(2, feed.Panes.Count);
            ChatLine[] chats = feed.Panes[0].Feed.Items
                .Where(line => line.Event is LiveEventKind.GuardChat or LiveEventKind.GuardEmoticonChat)
                .ToArray();
            Assert.Equal(["demo-5", "demo-17", "demo-29", "demo-41", "guard-emote"], chats.Select(line => line.Id));
            Assert.All(chats, line =>
            {
                Assert.Equal(ReadMode.OnDisplay, line.ReadMode);
                Assert.False(line.IsUnread);
                Assert.False(line.CanMarkRead);
            });
            // 每轮样例各有一条礼物、SC 和大航海进场需要手动已读。
            Assert.Equal(12, feed.TotalUnread);
            ChatLine sc = feed.Panes[1].Feed.Items.First(item => item.Kind == MessageKind.SuperChat);
            feed.Rows.Read(sc);
            Assert.True(sc.IsMarkedRead);
            Assert.Equal(11, feed.TotalUnread);
            feed.Rows.Pin(sc);
            Assert.Contains(sc, feed.Panes[1].Feed.Pinned);
            Assert.Contains(sc, feed.Panes[1].Feed.Items);
            UiHost.Render(owner, "workspace-wide");
            workspace.Separate(FeedGroup.SuperChat);
            await Flush();
            Assert.Equal(3, feed.Panes.Count);
            WorkspaceLayout saved = Assert.IsType<WorkspaceLayout>(settings.ChatLayout.Workspace);
            Assert.True(saved.IsValid());
            workspace.OpenFloating(saved, FeedGroup.SuperChat);
            await Flush();
            PanelWindow window = Assert.Single(workspace.Windows);
            Assert.True(window.IsVisible);
            UiHost.Render(window, "workspace-floating");
            window.Close();
            await Flush();
            Assert.Empty(workspace.Windows);
            Assert.True(workspace.Split);
            owner.Width = 364;
            await Flush();
            Assert.False(workspace.Split);
            Assert.Single(feed.Panes);
            workspace.Select(FeedGroup.SuperChat);
            await Flush();
            Assert.Equal(4, feed.Panes[0].Feed.Items.Count);
            Assert.True(feed.Panes[0].Feed.Items[0].IsMarkedRead);
            UiHost.Render(owner, "workspace-single");

            settings.OnlyUnread = true;
            Apply();
            timeline.Accept(SampleMessages.At(56));
            timeline.Accept(SampleMessages.At(60));
            feed.Tick();
            Assert.Equal(3, feed.Panes[0].Feed.Items.Count);
            workspace.Select(FeedGroup.None);
            Assert.All(feed.Panes[0].Feed.Items, line => Assert.True(line.CanMarkRead && !line.IsMarkedRead));
            settings.OnlyUnread = false;
            Apply();
            owner.Width = 812;
            await Flush();
            Assert.True(workspace.Split);
            Assert.Contains(feed.Panes, pane => pane.Feed.Pinned.Contains(sc));
            Assert.Empty(notices);
        }
        finally
        {
            workspace.Close();
            owner.Close();
        }
    });
}
