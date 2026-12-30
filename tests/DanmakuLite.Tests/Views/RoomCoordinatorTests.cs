using System.IO;
using System.Windows;
using System.Windows.Controls;
using DanmakuLite.Bilibili.Api;
using DanmakuLite.Bilibili.Messages;
using DanmakuLite.Models;
using DanmakuLite.Models.Layout;
using DanmakuLite.Models.Settings;
using DanmakuLite.Services.Persistence;
using DanmakuLite.Services.Rooms;
using DanmakuLite.Tests.Services;
using DanmakuLite.Tests.Shared;

namespace DanmakuLite.Tests.Views;

[Collection(nameof(WpfCollection))]
public sealed class RoomCoordinatorTests(WpfTestHost host)
{
    private static readonly Room First = new(101, 10, "模拟主播", "未开播", false, null);

    private Task WithWindowAsync(TestRoomStream stream, Func<MainWindow, Task> test) => host.RunTaskAsync(async () =>
    {
        DirectoryInfo folder = Directory.CreateTempSubdirectory("DanmakuLite-");
        try
        {
            LocalStore store = new(folder.FullName);
            store.SaveSettings(new AppSettings { CheckForUpdates = false, MaintainPresence = false });
            MainWindow window = new(store, stream);
            try
            {
                window.Navigate(Screen.Rooms);
                await test(window);
            }
            finally
            {
                window.Exit();
            }
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    });

    [Fact]
    public Task MarkAllReadTracksOtherTabsEvenWhenTheCurrentTabStaysEmpty() =>
        WithWindowAsync(new TestRoomStream(First), async window =>
        {
            MenuItem Command(ToolbarAction action) => window.HeaderActions.Menu.Items.OfType<MenuItem>()
                .Single(item => Equals(item.Tag, action));

            MenuItem all = Command(ToolbarAction.MarkRead);
            MenuItem current = Command(ToolbarAction.MarkCurrentRead);
            Assert.False(all.IsEnabled);
            await window.RoomConnection.SelectAsync(First.RoomId);
            Command(ToolbarAction.Presets).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            window.Chat.Tabs[FeedGroup.Chat].IsChecked = true;
            Assert.False(all.IsEnabled);
            Assert.False(current.IsEnabled);
            RoomSession session = Assert.IsType<RoomSession>(window.Session);
            session.Timeline.Accept(new LiveMessage(MessageKind.Gift, "观众", "小礼物", DateTimeOffset.UtcNow));
            window.Chat.Refresh();
            Assert.True(all.IsEnabled);
            Assert.Equal("全部已读 · 1 条未读", all.Header);
            Assert.False(current.IsEnabled);
            all.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Assert.False(all.IsEnabled);
            Assert.False(current.IsEnabled);
            Assert.Equal(0, window.Chat.Tabs.All.Unread);
        });

    [Fact]
    public Task RoomHeaderGrowsForTheFullAnchorNameAndShrinksWhenSpaceReturns()
    {
        Room wide = First with { Name = "春日里的小船听风一直航行AcrossTheSea0123456789" };
        return WithWindowAsync(new TestRoomStream(wide), async window =>
        {
            await window.RoomConnection.SelectAsync(wide.RoomId);
            foreach (int width in new[] { 240, 840, 336 })
            {
                window.Header.Measure(new Size(width, double.PositiveInfinity));
                window.Header.Arrange(new Rect(0, 0, width, window.Header.DesiredSize.Height));
                window.Header.UpdateLayout();
                Assert.Equal(wide.Name, window.RoomName.Text);
                Assert.Equal(TextTrimming.None, window.RoomName.TextTrimming);
                Assert.Equal(TextWrapping.Wrap, window.RoomName.TextWrapping);
                Assert.Equal(width < 840, window.RoomName.ActualHeight > window.RoomName.FontSize * 2);
                Point bottom = window.RoomName.TranslatePoint(new Point(window.RoomName.ActualWidth,
                    window.RoomName.ActualHeight), window.Header);
                Assert.InRange(bottom.Y, 1, window.Header.ActualHeight + 1);
                Assert.InRange(bottom.X, 1, width - window.HeaderActions.RestingWidth);
            }
        });
    }

    [Fact]
    public Task LateLookupCannotReplaceANewerSelectionOrRedirectTheWindow()
    {
        TaskCompletionSource<Room> late = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Room second = First with { RoomId = 102, Name = "当前主播" };
        TestRoomStream stream = new(second)
        {
            Lookup = (id, _) => id == First.RoomId ? late.Task : Task.FromResult(second)
        };
        return WithWindowAsync(stream, async window =>
        {
            Task first = window.RoomConnection.SelectAsync(First.RoomId);
            Assert.True(window.RoomConnection.Selecting);
            await window.RoomConnection.SelectAsync(102);
            Assert.Equal(1, stream.RefreshCount);
            window.Navigate(Screen.Settings);
            Assert.False(window.RoomConnection.Selecting);
            window.Navigate(Screen.Rooms);
            await window.RoomConnection.SelectAsync(102);

            late.SetResult(First);
            await first;

            Assert.Equal(Screen.Chat, window.Page);
            Assert.Same(second, window.Session?.Room);
            Assert.Equal(second.Name, window.RoomName.Text);
            Assert.Equal("未开播", window.StateLabel.Text);
            Assert.Equal(2, stream.RefreshCount);
            Assert.Equal(0, stream.ListenCount);
        });
    }

    [Fact]
    public Task DraftAndHistoryFollowBothTheRoomAndTheBroadcaster()
    {
        Room other = First with { UserId = 11, Name = "另一位主播" };
        Queue<Room> answers = new([First, First, other, First]);
        TestRoomStream stream = new(First) { Lookup = (_, _) => Task.FromResult(answers.Dequeue()) };
        return WithWindowAsync(stream, async window =>
        {
            await window.RoomConnection.SelectAsync(101);
            RoomSession? original = window.Session;
            Assert.NotNull(original);
            original.Timeline.Accept(new LiveMessage(MessageKind.Chat, "观众", "原消息", DateTimeOffset.UtcNow));
            window.Chat.Composer.Input.Text = "原房间草稿";

            window.Navigate(Screen.Rooms);
            await window.RoomConnection.SelectAsync(101);
            Assert.Same(original.Timeline, window.Session?.Timeline);
            Assert.Equal("原房间草稿", window.Chat.Draft);

            window.Navigate(Screen.Rooms);
            await window.RoomConnection.SelectAsync(101);
            Assert.NotSame(original.Timeline, window.Session?.Timeline);
            Assert.Equal(other.Name, window.RoomName.Text);
            Assert.Empty(window.Chat.Draft);

            window.Navigate(Screen.Rooms);
            await window.RoomConnection.SelectAsync(101);
            Assert.Equal("原房间草稿", window.Chat.Draft);
            window.RoomConnection.Forget();
            Assert.Null(window.Session);
            Assert.Empty(window.Chat.Draft);
        });
    }

    private static void SignIn(MainWindow window, string credential = "test-a")
    {
        string data = $$"""[{"Name":"SESSDATA","Value":"{{credential}}"},{"Name":"DedeUserID","Value":"71"}]""";
        window.SignedIn(new Account(71, "模拟观众", null), data);
    }

    private static async Task EnterAndSignInAsync(MainWindow window)
    {
        await window.RoomConnection.SelectAsync(First.RoomId);
        window.OpenLogin();
        SignIn(window);
        Assert.Equal(Screen.Chat, window.Page);
    }

    [Fact]
    public Task LiveRoomPrefetchesBeforeEditingWithoutWaitingForTheConnectionOrBlockingIt()
    {
        Room live = First with { IsLive = true };
        TaskCompletionSource<int?> result = new(TaskCreationOptions.RunContinuationsAsynchronously);
        List<(long Room, long User)> queries = [];
        TestRoomStream stream = new(live)
        {
            LoadLimit = (room, user, _) =>
            {
                queries.Add((room, user));
                return result.Task;
            },
            Listen = (_, _, _, ct) => Task.Delay(Timeout.Infinite, ct)
        };

        return WithWindowAsync(stream, async window =>
        {
            await window.RoomConnection.SelectAsync(live.RoomId);
            Assert.Empty(queries);
            window.OpenLogin();
            SignIn(window);
            Assert.Equal([(live.RoomId, 71L)], queries);
            Assert.Empty(window.Chat.Draft);
            Assert.Equal(2, stream.ListenCount);
            window.Chat.Composer.Input.Text = "你好";
            Assert.Equal("4/—", window.Chat.Composer.LengthLabel.Text);
            result.SetResult(40);
            await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.Background);
            Assert.Equal("4/40", window.Chat.Composer.LengthLabel.Text);
            Assert.Single(queries);
        });
    }

    [Fact]
    public Task OfflineRoomUsesTheSameProfileForTheBadgeAndBothKindsOfPosts()
    {
        ComposerStub api = new();
        TestRoomStream stream = new(First)
        {
            Composer = api,
            Profile = api.Profile,
            Send = (_, _, _, _) => Task.CompletedTask
        };
        return WithWindowAsync(stream, async window =>
        {
            await EnterAndSignInAsync(window);
            Assert.False(window.Chat.Composer.LikeButton.IsEnabled);
            Assert.Contains("星光", Assert.IsType<string>(window.Chat.Composer.MedalButton.ToolTip));
            window.Chat.Composer.Input.Text = "晚上好";
            await window.RoomConnection.SendAsync(null);
            Assert.Equal(api.Profile.Style, stream.LastStyle);
            await window.RoomConnection.SendAsync(new LiveEmoticon("模拟表情", "微笑", "test-face", null));
            Assert.Equal(api.Profile.Style, stream.LastStyle);
            Assert.Equal(0, api.PolicyRequests);
            Assert.Equal(0, api.WallRequests);
            Assert.Equal(0, api.OptionRequests);
        });
    }

    [Fact]
    public Task OfflineRoomPrefetchesOnLoginAndUsesTheLimitOnlyForText()
    {
        List<(long Room, long User)> queries = [];
        List<(string Text, LiveEmoticon? Image)> sent = [];
        TestRoomStream stream = new(First)
        {
            LoadLimit = (room, user, _) =>
            {
                queries.Add((room, user));
                return Task.FromResult<int?>(7);
            },
            Send = (_, text, image, _) =>
            {
                sent.Add((text, image));
                return Task.CompletedTask;
            }
        };
        return WithWindowAsync(stream, async window =>
        {
            await EnterAndSignInAsync(window);
            Assert.Equal([(101L, 71L)], queries);
            window.Chat.Composer.Input.Text = "A中😀好";
            Assert.Equal([(101L, 71L)], queries);
            await window.RoomConnection.SendAsync(null);
            Assert.Empty(sent);
            Assert.False(window.Chat.Sending);
            Assert.Equal("A中😀好", window.Chat.Draft);

            LiveEmoticon selected = new("模拟表情", "微笑", "test-face", null);
            await window.RoomConnection.SendAsync(selected);
            Assert.Same(selected, Assert.Single(sent).Image);
            Assert.Equal("A中😀好", window.Chat.Draft);
            window.Chat.Composer.Input.Text = "  A中😀  ";
            await window.RoomConnection.SendAsync(null);
            Assert.Equal(2, sent.Count);
            Assert.Equal("A中😀", sent[1].Text);
            Assert.Null(sent[1].Image);
            Assert.Empty(window.Chat.Draft);
            Assert.Single(queries);
        });
    }

    [Fact]
    public Task AFailedLimitLookupDoesNotSignOutOrPreventSending()
    {
        string? sent = null;
        TestRoomStream stream = new(First)
        {
            LoadLimit = (_, _, _) => Task.FromException<int?>(new BilibiliException(-101, "模拟查询失败")),
            Send = (_, text, _, _) =>
            {
                sent = text;
                return Task.CompletedTask;
            }
        };
        return WithWindowAsync(stream, async window =>
        {
            await EnterAndSignInAsync(window);
            window.Chat.Composer.Input.Text = "A中😀";
            Assert.Equal("7/—", window.Chat.Composer.LengthLabel.Text);
            Assert.True(window.Chat.Composer.Send.IsEnabled);
            await window.RoomConnection.SendAsync(null);
            Assert.Equal("A中😀", sent);
            Assert.Empty(window.Chat.Draft);
        });
    }

    [Fact]
    public Task RestoringADraftAfterSwitchingRoomsOrLoggingInReadsFreshLimits()
    {
        int calls = 0;
        TestRoomStream stream = new(First)
        {
            Lookup = (id, _) => Task.FromResult(First with { RoomId = id }),
            LoadLimit = (_, _, _) => Task.FromResult<int?>(4 * ++calls)
        };
        return WithWindowAsync(stream, async window =>
        {
            await EnterAndSignInAsync(window);
            window.Chat.Composer.Input.Text = "晚上好";
            Assert.False(window.Chat.Composer.Send.IsEnabled);
            window.Navigate(Screen.Rooms);
            await window.RoomConnection.SelectAsync(102);
            Assert.Empty(window.Chat.Draft);
            Assert.True(window.Chat.Composer.Send.IsEnabled);
            Assert.Equal(2, calls);
            window.Navigate(Screen.Rooms);
            await window.RoomConnection.SelectAsync(101);
            Assert.Equal("晚上好", window.Chat.Draft);
            Assert.Equal("6/12", window.Chat.Composer.LengthLabel.Text);
            Assert.True(window.Chat.Composer.Send.IsEnabled);
            window.SessionExpired();
            Assert.False(window.Chat.Composer.Send.IsEnabled);
            window.OpenLogin();
            SignIn(window, "test-b");
            Assert.Equal("6/16", window.Chat.Composer.LengthLabel.Text);
            Assert.Equal(4, calls);
        });
    }

    [Fact]
    public Task SendingWhileOfflineLocksOnlyTheRequestAndPreservesTheNextDraft()
    {
        TaskCompletionSource pending = new(TaskCreationOptions.RunContinuationsAsynchronously);
        List<(long RoomId, string Text, LiveEmoticon? Emoticon)> sent = [];
        TestRoomStream stream = new(First)
        {
            Send = (roomId, text, emoticon, _) =>
            {
                sent.Add((roomId, text, emoticon));
                return pending.Task;
            }
        };

        return WithWindowAsync(stream, async window =>
        {
            await EnterAndSignInAsync(window);
            window.Chat.Composer.Input.Text = "  晚上好 ";
            Task send = window.RoomConnection.SendAsync(null);
            Assert.True(window.Chat.Sending);
            Assert.Empty(window.Chat.Draft);
            window.Chat.Composer.Input.Text = "接着聊";
            await window.RoomConnection.SendAsync(null);
            Assert.Single(sent);
            Assert.Equal(First.RoomId, sent[0].RoomId);
            Assert.Equal("晚上好", sent[0].Text);
            Assert.Null(sent[0].Emoticon);

            window.OpenLogin();
            Assert.Equal(Screen.Chat, window.Page);
            pending.SetException(new IOException("模拟连接中断"));
            await send;

            Assert.False(window.Chat.Sending);
            Assert.Equal("接着聊", window.Chat.Draft);
            Assert.Single(sent);
        });
    }

    [Fact]
    public Task EmoticonSendUsesTheSelectedImageAndDoesNotClearTheText()
    {
        LiveEmoticon? sent = null;
        TestRoomStream stream = new(First)
        {
            Send = (_, _, image, _) =>
            {
                sent = image;
                return Task.CompletedTask;
            }
        };

        return WithWindowAsync(stream, async window =>
        {
            await EnterAndSignInAsync(window);
            window.Chat.Composer.Input.Text = "未提交";
            LiveEmoticon selected = new("模拟表情", "微笑", "test-face", null);
            await window.RoomConnection.SendAsync(selected);
            Assert.Same(selected, sent);
            Assert.False(window.Chat.Sending);
            Assert.Equal("未提交", window.Chat.Draft);
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task OnlyTheFailingLoginCanExpireWhileASendIsInFlight(bool signedInAgain)
    {
        TaskCompletionSource response = new(TaskCreationOptions.RunContinuationsAsynchronously);
        int sends = 0;
        TestRoomStream stream = new(First)
        {
            Send = (_, _, _, _) => ++sends == 1 ? response.Task : Task.CompletedTask
        };

        return WithWindowAsync(stream, async window =>
        {
            await EnterAndSignInAsync(window);
            window.Chat.Composer.Input.Text = "当前草稿";
            Task send = window.RoomConnection.SendAsync(null);
            if (signedInAgain)
            {
                SignIn(window, "test-b");
            }

            response.SetException(new BilibiliException(-101, "登录已失效"));
            await send;

            Assert.False(window.Chat.Sending);
            Assert.Equal("当前草稿", window.Chat.Draft);
            await window.RoomConnection.SendAsync(null);
            Assert.Equal(signedInAgain ? 2 : 1, sends);
            Assert.Equal(signedInAgain ? Screen.Chat : Screen.Login, window.Page);
            Assert.Equal(signedInAgain ? "" : "当前草稿", window.Chat.Draft);
        });
    }

    [Fact]
    public Task LateSendFailureCannotRestoreAnOldDraftAfterLeaving()
    {
        TaskCompletionSource response = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestRoomStream stream = new(First) { Send = (_, _, _, _) => response.Task };
        return WithWindowAsync(stream, async window =>
        {
            await EnterAndSignInAsync(window);
            window.Chat.Composer.Input.Text = "原房间";
            Task send = window.RoomConnection.SendAsync(null);
            window.RoomConnection.Forget();
            window.Chat.Composer.Input.Text = "新会话";
            response.SetException(new BilibiliException(-101, "旧会话"));
            await send;

            Assert.Equal(Screen.Chat, window.Page);
            Assert.Equal("新会话", window.Chat.Draft);
            Assert.False(window.Chat.Sending);
        });
    }
}
