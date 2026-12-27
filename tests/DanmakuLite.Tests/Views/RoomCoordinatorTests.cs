using System.IO;
using DanmakuLite.Bilibili.Api;
using DanmakuLite.Bilibili.Messages;
using DanmakuLite.Models;
using DanmakuLite.Services.Persistence;
using DanmakuLite.Services.Rooms;
using DanmakuLite.Tests.Services;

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
}
