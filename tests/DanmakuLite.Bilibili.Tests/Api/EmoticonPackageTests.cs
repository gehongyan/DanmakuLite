using System.Text.Json;
using DanmakuLite.Bilibili.Api;

namespace DanmakuLite.Bilibili.Tests.Api;

public sealed class EmoticonPackageTests
{
    private const string PersonalPacks = """
        {"code":0,"data":{"data":[
          {"pkg_type":5,"pkg_id":11,"pkg_name":"装扮表情","pkg_perm":1,"current_cover":"http://i0.hdslb.com/a.png",
           "emoticons":[
             {"perm":1,"emoji":"比心","emoticon_unique":"upower_11_海边 比心"},
             {"perm":0,"emoji":"未解锁","emoticon_unique":"upower_11_locked"},
             {"perm":1,"emoji":"空白","emoticon_unique":"   "},
             {"perm":1,"emoji":"控制字符","emoticon_unique":"upower_11_\t"}]},
          {"pkg_type":5,"pkg_id":12,"pkg_name":"装扮表情","pkg_perm":1,"current_cover":"https://invalid.example.com/b.png",
           "emoticons":[
             {"perm":1,"emoji":"比心","emoticon_unique":"upower_12_比心"},
             {"perm":1,"emoji":"重复","emoticon_unique":"upower_12_比心"}]},
          {"pkg_type":5,"pkg_id":13,"pkg_perm":0,"emoticons":[{"perm":1,"emoji":"包未解锁","emoticon_unique":"upower_13"}]},
          {"pkg_type":5,"pkg_id":0,"pkg_perm":1,"emoticons":[{"perm":1,"emoji":"包无效","emoticon_unique":"upower_0"}]}
        ]}}
        """;

    private const string Names = """
        {"code":0,"data":{"packages":[{"id":12,"text":"星空收藏集"},{"id":11,"text":"海边装扮"}]}}
        """;

    [Fact]
    public async Task SameDisplayNamesStayInTheirOwnPackagesAndUseTrustedCovers()
    {
        ApiHandler handler = new();
        handler.Queue(PersonalPacks);
        handler.Queue((req, _) =>
        {
            Assert.Equal(HttpMethod.Get, req.Method);
            Assert.NotNull(req.RequestUri);
            Assert.Equal("https://api.bilibili.com/x/emote/package?business=reply&ids=11,12",
                Uri.UnescapeDataString(req.RequestUri.AbsoluteUri));
            return Task.FromResult(ApiHandler.Reply(Names));
        });
        using BilibiliClient client = handler.SignedIn();
        IReadOnlyList<LiveEmoticon> items = await client.GetEmoticonsAsync(321, default);
        Assert.Equal(2, handler.RequestCount);
        Assert.All(items, item => Assert.True(item.IsPersonal));
        Assert.Equal([11L, 12L], items.Select(item => item.PackageId));
        Assert.Equal(["海边装扮", "星空收藏集"], items.Select(item => item.Package));
        Assert.Equal(["upower_11_海边 比心", "upower_12_比心"], items.Select(item => item.Unique));
        Assert.Equal("https://i0.hdslb.com/a.png", items[0].PackageCover);
        Assert.Null(items[1].PackageCover);
    }

    [Fact]
    public async Task MoreThan1024ImagesDoNotHideTheLastPackage()
    {
        ApiHandler handler = new();
        var packages = Enumerable.Range(11, 2).Select(id => new
        {
            pkg_id = id,
            pkg_type = 5,
            pkg_name = "装扮表情",
            pkg_perm = 1,
            emoticons = Enumerable.Range(0, id == 11 ? 1025 : 1).Select(index => new
            {
                perm = 1,
                emoji = $"表情{index}",
                emoticon_unique = $"upower_{id}_{index}"
            })
        });
        handler.Queue(JsonSerializer.Serialize(new { code = 0, data = new { data = packages } }));
        handler.Queue(Names);
        using BilibiliClient client = handler.SignedIn();
        IReadOnlyList<LiveEmoticon> items = await client.GetEmoticonsAsync(321, default);
        Assert.Equal(1026, items.Count);
        Assert.Equal("upower_11_1024", items[1024].Unique);
        Assert.Equal("星空收藏集", items[^1].Package);
    }

    [Fact]
    public async Task OnlyNamesAreCachedAndTheCacheDoesNotSurviveAccountChanges()
    {
        ApiHandler handler = new();
        handler.Queue(PersonalPacks);
        handler.Queue(Names);
        handler.Queue(PersonalPacks.Replace("upower_12_比心", "upower_12_更新"));
        handler.Queue(PersonalPacks);
        handler.Queue(Names.Replace("星空收藏集", "新版收藏集"));
        using BilibiliClient client = handler.SignedIn();
        await client.GetEmoticonsAsync(321, default);
        IReadOnlyList<LiveEmoticon> updated = await client.GetEmoticonsAsync(456, default);
        Assert.Equal(3, handler.RequestCount);
        Assert.Equal("upower_12_更新", updated[1].Unique);
        Assert.Equal("星空收藏集", updated[1].Package);
        client.ImportSession(client.ExportSession());
        IReadOnlyList<LiveEmoticon> afterLogin = await client.GetEmoticonsAsync(456, default);
        Assert.Equal("新版收藏集", afterLogin[1].Package);
        Assert.Equal(5, handler.RequestCount);
    }

    [Fact]
    public async Task NameLookupFailureKeepsUsableStickersAndOriginalPackageIds()
    {
        ApiHandler handler = new();
        handler.Queue(PersonalPacks);
        handler.Queue("""{"code":-404}""");
        using BilibiliClient client = handler.SignedIn();
        IReadOnlyList<LiveEmoticon> items = await client.GetEmoticonsAsync(321, default);
        Assert.Equal([11L, 12L], items.Select(item => item.PackageId));
        Assert.All(items, item => Assert.False(string.IsNullOrWhiteSpace(item.Package)));
        Assert.Equal(["upower_11_海边 比心", "upower_12_比心"], items.Select(item => item.Unique));
    }

    [Fact]
    public async Task MobilePanelKeepsLiveStickersAndExcludesInlineTextEmoji()
    {
        ApiHandler handler = new();
        handler.Queue("""
            {"code":0,"data":{"data":[
              {"pkg_type":3,"emoticons":[{"perm":1,"emoji":"[笑]","emoticon_unique":"emoji_3"}]},
              {"pkg_type":1,"emoticons":[{"perm":1,"emoji":"打卡","emoticon_unique":"official_1"}]},
              {"pkg_type":2,"emoticons":[{"perm":1,"emoji":"贴贴","emoticon_unique":"room_2"}]},
              {"pkg_type":4,"pkg_perm":0,"emoticons":[{"perm":1,"emoji":"禁止","emoticon_unique":"upower_5"}]},
              {"pkg_type":4,"emoticons":[{"perm":1,"emoji":"加油","emoticon_unique":"upower_4"}]}
            ]}}
            """);
        using BilibiliClient client = handler.SignedIn();
        IReadOnlyList<LiveEmoticon> items = await client.GetEmoticonsAsync(321, default);
        Assert.Equal(["official_1", "room_2", "upower_4"], items.Select(item => item.Unique));
        Assert.Equal(
        [
            EmoticonCategory.General,
            EmoticonCategory.Room,
            EmoticonCategory.Charge
        ], items.Select(i => i.Category));
        Assert.Equal(1, handler.RequestCount);
    }
}
