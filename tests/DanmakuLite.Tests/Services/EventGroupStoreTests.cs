using System.IO;
using System.Text.Json;
using DanmakuLite.Bilibili.Messages;
using DanmakuLite.Models;
using DanmakuLite.Models.Layout;
using DanmakuLite.Services.Persistence;

namespace DanmakuLite.Tests.Services;

public sealed class EventGroupStoreTests : IDisposable
{
    private const FeedGroup First = (FeedGroup)(1 << 10);
    private const FeedGroup Last = (FeedGroup)(1 << 29);
    private readonly string _folder = Path.Combine(AppContext.BaseDirectory, Guid.NewGuid().ToString("N"));

    private AppSettings Restart(AppSettings settings)
    {
        new LocalStore(_folder).SaveSettings(settings);
        return new LocalStore(_folder).ReadSettings();
    }

    private AppSettings Read(object layout)
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllBytes(Path.Combine(_folder, "settings.json"),
            JsonSerializer.SerializeToUtf8Bytes(new { Opacity = 47, ChatLayout = layout }));
        AppSettings settings = new LocalStore(_folder).ReadSettings();
        Assert.Equal(47, settings.Opacity);
        return settings;
    }

    [Fact]
    public void GroupsAndTheirDockedOrFloatingLocationsSurviveModeChangesAndRestarts()
    {
        ChatLayout layout = new()
        {
            Columns = 3,
            Groups = [new(Last, "打赏", [LiveEventKind.Gift, LiveEventKind.SuperChat], false),
                new(First, "欢迎", [LiveEventKind.Enter])]
        };
        WorkspaceLayout workspace = WorkspaceLayout.Create(layout, 3).Float(Last, -58, 24)
            .AddTool(FeedGroup.Rank, false).AddTool(FeedGroup.Captions, true);
        AppSettings settings = new()
        { ChatLayout = layout with { Workspace = workspace } };
        settings.SwitchPreset("主播");
        Assert.Empty(settings.ChatLayout.Groups);
        settings.ChatLayout = new ChatLayout { Groups = [new(Last, "提醒", [LiveEventKind.Warning])] };
        settings = Restart(settings);
        Assert.Equal("提醒", Assert.Single(settings.ChatLayout.Groups).Name);
        settings.SwitchPreset("观众");
        settings = Restart(settings);
        Assert.Equal([Last, First], settings.ChatLayout.Groups.Select(group => group.Id));
        EventGroup group = settings.ChatLayout.Groups[0];
        Assert.Equal("打赏", group.Name);
        Assert.Equal(new[] { LiveEventKind.Gift, LiveEventKind.SuperChat }, group.Events);
        Assert.False(group.KeepOriginal);
        Assert.True(settings.ChatLayout.Groups[1].KeepOriginal);
        WorkspaceLayout? restored = settings.ChatLayout.Workspace;
        Assert.NotNull(restored);
        Assert.Equal(workspace.Root, restored.Root);
        Assert.Equal(Last, Assert.Single(restored.Floating).Groups);
        settings.ResetPreset();
        Assert.Empty(settings.ChatLayout.Groups);
        settings.SwitchPreset("主播");
        Assert.Equal("提醒", Assert.Single(settings.ChatLayout.Groups).Name);
    }

    [Fact]
    public void PartialDamageKeepsOnlyNamedUniqueGroupsWithOrderedReadableEvents()
    {
        LiveEventKind[] events = [LiveEventKind.Chat];
        object?[] groups =
        [
            null, 3, new { Id = "1024", Name = "错误编号", Events = events },
            new { Id = FeedGroup.Rank, Name = "工具", Events = events },
            new { Id = FeedGroup.Gift, Name = "内置", Events = events },
            new { Id = First | Last, Name = "组合", Events = events },
            new { Id = 1 << 30, Name = "越界", Events = events },
            new { Id = First, Name = "  sc ", Events = events },
            new { Id = First, Name = "  ", Events = events },
            new { Id = First, Name = "名\n称", Events = events },
            new { Id = First, Name = new string('名', 13), Events = events },
            new { Id = First, Name = "VIP", Events = new[] { LiveEventKind.Rank, LiveEventKind.RoomChange } },
            new { Id = First, Name = " VIP ", Events = new object?[] { LiveEventKind.Gift, null, "0", -1, 999,
                LiveEventKind.Rank, LiveEventKind.RoomChange, LiveEventKind.Chat, LiveEventKind.Gift } },
            new { Id = First, Name = "同编号", Events = events },
            new { Id = Last, Name = "vip", Events = events },
            new { Id = Last, Name = "末组", Events = "bad" },
            new { Id = Last, Name = "末组", Events = events, KeepOriginal = "bad" }
        ];
        ChatLayout layout = Read(new { Groups = groups }).ChatLayout;
        Assert.Equal(["VIP", "末组"], layout.Groups.Select(group => group.Name));
        Assert.Equal([First, Last], layout.Groups.Select(group => group.Id));
        Assert.Equal(new[] { LiveEventKind.Gift, LiveEventKind.Chat }, layout.Groups[0].Events);
        Assert.All(layout.Groups, group => Assert.True(group.KeepOriginal));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MissingOrExtraCustomPaneDiscardsOnlyTheWorkspace(bool extra)
    {
        EventGroup[] groups = new[] { new EventGroup(First, "礼物提醒", [LiveEventKind.Gift]) };
        WorkspaceLayout workspace = extra
            ? new WorkspaceLayout(new PaneNode(FeedGroup.All | First), [new FloatingPane(Last, 25, 33)])
            : new WorkspaceLayout(new PaneNode(FeedGroup.All), []);
        Assert.True(workspace.IsValid());
        ChatLayout layout = Read(new { Groups = groups, Workspace = workspace, Columns = 3 }).ChatLayout;
        Assert.Null(layout.Workspace);
        Assert.Equal(3, layout.Columns);
        Assert.Equal(First, Assert.Single(layout.Groups).Id);
        Assert.True(WorkspaceLayout.Create(layout, 3).Contains(First));
    }

    [Fact]
    public void MalformedGroupsDoNotDiscardIndependentToolPanels()
    {
        WorkspaceLayout workspace = WorkspaceLayout.Create(new(), 2).AddTool(FeedGroup.Captions, true);
        ChatLayout layout = Read(new { Groups = "bad", Workspace = workspace }).ChatLayout;
        Assert.Empty(layout.Groups);
        Assert.NotNull(layout.Workspace);
        Assert.True(layout.Workspace.Contains(FeedGroup.Captions));
    }

    public void Dispose()
    {
        if (!Directory.Exists(_folder))
        {
            return;
        }

        File.Delete(Path.Combine(_folder, "settings.json"));
        Directory.Delete(_folder);
    }
}
