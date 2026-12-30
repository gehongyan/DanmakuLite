using DanmakuLite.Bilibili.Api;
using DanmakuLite.Bilibili.Messages;

namespace DanmakuLite.Bilibili.Tests.Api;

public sealed class ComposerApiTests
{
    private static readonly ComposerTarget Target = new(123, 456, 789);

    [Fact]
    public async Task ProfileSharesOneQuietRequestForLengthDisplayAndStyle()
    {
        ApiHandler handler = new();
        handler.Queue("""
            {"code":0,"data":{"info":{"uid":789},"property":{"danmu":{
              "room_id":"123","length":80,"mode":4,"color":"14893055"}},
              "medal":{"curr_weared_v2":{"id":11,"name":"云朵","level":21},"is_weared":true,
                "curr_show":{"id":12,"name":"望月","level":16,"v2_medal_color_start":"#0ACDEF"}}}}
            """);
        using BilibiliClient client = handler.SignedIn();
        ComposerProfile profile = await client.GetComposerProfileAsync(123, 789, default);

        Assert.Equal(80, profile.Length);
        Assert.Equal(new DanmakuStyle(14893055, 4), profile.Style);
        Assert.NotNull(profile.Medals);
        Assert.Equal(11, profile.Medals.WornId);
        Assert.Equal(12, profile.Medals.DisplayId);
        Assert.Equal(new FanMedal("望月", 16, ColorStart: "#0ACDEF"), profile.Medals.Display);
        Assert.Contains("not_mock_enter_effect=1", Assert.Single(handler.Requests).Uri.Query);
    }

    [Fact]
    public async Task QuietMedalCheckKeepsTheRealAnchorWhenTheWornIdIsMissing()
    {
        ApiHandler handler = new();
        handler.Queue("""
            {"code":0,"data":{"info":{"uid":789},"medal":{"is_weared":true,
              "curr_weared":{"target_id":456},"curr_weared_v2":{"id":0,"ruid":567},
              "curr_show":{"id":12,"ruid":456,"name":"望月","level":16}}}}
            """);
        handler.Queue("""
            {"code":0,"data":{"info":{"uid":789},"medal":{"curr_show":null,
              "curr_weared":{"medal_id":13,"medal_name":"晴天","level":7}}}}
            """);
        handler.Queue("""
            {"code":0,"data":{"info":{"uid":789},"medal":{
              "curr_weared":{"medal_id":13,"medal_name":"晴天","level":7}}}}
            """);
        using BilibiliClient client = handler.SignedIn();

        Assert.Equal(new RoomMedals(new FanMedal("望月", 16), 12, 0, 456, 567, true),
            await client.Composer.GetRoomMedalsAsync(Target, default));
        Assert.Equal(new RoomMedals(null, 0, 13), await client.Composer.GetRoomMedalsAsync(Target, default));
        Assert.Equal(new RoomMedals(new FanMedal("晴天", 7), 13, 13),
            await client.Composer.GetRoomMedalsAsync(Target, default));
        Assert.All(handler.Requests, request =>
            Assert.Equal("/xlive/web-room/v1/index/getInfoByUser?room_id=123&not_mock_enter_effect=1",
                request.Uri.PathAndQuery));
    }

    [Fact]
    public async Task MedalPanelReadsSpecialAndOrdinaryRowsOnceAndHonorsTheLastPageEvenIfMoreIsTrue()
    {
        ApiHandler handler = new();
        handler.Queue("""
            {"code":0,"data":{"total_number":215,
              "page_info":{"has_more":true,"next_page":2,"next_light_status":0,"total_page":5},
              "special_list":[{"anchor_info":{"nick_name":"主播甲"},
                "medal":{"uid":789,"target_id":456,"medal_id":15,"wearing_status":1},
                "uinfo_medal":{"id":15,"name":"晚霞","level":19,"guard_level":2}}],
              "list":[{"anchor_info":{"nick_name":"主播乙"},
                "medal":{"target_id":567,"medal_id":18,"wearing_status":0,
                  "medal_name":"星云","level":5,"medal_color_start":66051}},
                {"medal":{"target_id":456,"medal_id":15,"medal_name":"晚霞","level":19}},
                {"medal":{"medal_id":0}}]}}
            """);
        handler.Queue("""
            {"code":0,"data":{"total_number":51,"page_info":{"has_more":true,"next_page":3,"total_page":2},
              "list":[{"medal":{"uid":789,"target_id":777,"medal_id":19,"medal_name":"晴天","level":7}}]}}
            """);
        handler.Queue("""{"code":0,"data":{"list":[{"medal":{"uid":788}}]}}""");
        using BilibiliClient client = handler.SignedIn();
        MedalPage page = await client.Composer.GetMedalsAsync(Target, new MedalCursor(), default);
        Assert.Equal("/xlive/app-ucenter/v1/fansMedal/panel?target_id=456&source=1&page=1&page_size=50",
            Assert.Single(handler.Requests).Uri.PathAndQuery);
        Assert.Equal(new OwnedMedal(15, 456, "主播甲", new FanMedal("晚霞", 19, 2), true), page.Items[0]);
        FanMedal second = new("星云", 5, ColorStart: "#010203");
        Assert.Equal(new OwnedMedal(18, 567, "主播乙", second, false), page.Items[1]);
        Assert.Equal(2, page.Items.Count);
        Assert.Equal(new MedalCursor(2, 0), page.Next);
        MedalPage last = await client.Composer.GetMedalsAsync(Target, page.Next!, default);
        Assert.EndsWith("page=2&page_size=50&light_status=0", handler.Requests.Last().Uri.Query);
        Assert.Null(last.Next);
        Assert.Equal(19, Assert.Single(last.Items).Id);

        BilibiliException error = await Assert.ThrowsAsync<BilibiliException>(
            () => client.Composer.GetMedalsAsync(Target, new MedalCursor(), default));
        Assert.Equal(-101, error.Code);
    }

    [Theory]
    [InlineData(0, 1, false, false)]
    [InlineData(1, 0, false, true)]
    [InlineData(0, 1, true, true)]
    public async Task MedalPreferencesDoNotConfuseAnAccountsOwnRoomWithAnotherRoom(
        int personal, int room, bool host, bool expected)
    {
        ApiHandler handler = new();
        handler.Queue($$$$"""
            {"code":0,"data":{"uid":789,"configs":{"only_show_wearing":{"status":1},
              "show_current_anchor_medal":{"status":{{{{personal}}}}},
              "show_current_room_medal":{"status":{{{{room}}}}} }}}
            """);
        using BilibiliClient client = handler.SignedIn();
        ComposerTarget target = host ? Target with { AnchorId = Target.UserId } : Target;
        Assert.Equal(expected, await client.Composer.PrefersRoomMedalAsync(target, default));
        Assert.Equal("/xlive/web-ucenter/v1/labs/ConfigPlugs", Assert.Single(handler.Requests).Uri.PathAndQuery);
    }

    [Fact]
    public async Task StyleOptionsKeepLockedItemsAndRejectMalformedValues()
    {
        ApiHandler handler = new();
        handler.Queue("""
            {"code":0,"data":{"group":[{"name":"普","color":[
              {"name":"白色","color":"16777215","status":1},{"color_hex":"123abc","status":0},
              {"color":16777216,"status":1}]}],"mode":[{"mode":1,"status":1},{"mode":4,"status":1},
              {"mode":5,"status":0},{"mode":3,"status":1}]}}
            """);
        using BilibiliClient client = handler.SignedIn();
        DanmakuOptions options = await client.Composer.GetOptionsAsync(Target, default);

        Assert.Equal("/xlive/web-room/v1/dM/GetDMConfigByGroup?room_id=123",
            Assert.Single(handler.Requests).Uri.PathAndQuery);
        Assert.Equal([1, 5, 4], options.Modes.Select(item => item.Value));
        Assert.False(options.Modes[1].Enabled);
        Assert.Equal(2, options.Colors.Count);
        Assert.Equal(new DanmakuOption(0xffffff, "白色", true, "普通"), options.Colors[0]);
        Assert.Equal(new DanmakuOption(0x123abc, "#123ABC", false, "普通"), options.Colors[1]);
    }

    [Fact]
    public async Task PostsOnlyTheRequestedChangeWithCsrf()
    {
        ApiHandler handler = new();
        Expect("/xlive/app-ucenter/v1/fansMedal/wear", "medal_id=15", "target_id=0");
        Expect("/xlive/app-ucenter/v1/fansMedal/take_off", "medal_id=15", "target_id=0");
        Expect("/xlive/web-room/v1/dM/AjaxSetConfig", "room_id=123", "color=0x010203");
        Expect("/xlive/web-room/v1/dM/AjaxSetConfig", "room_id=123", "mode=4");
        using BilibiliClient client = handler.SignedIn();

        await client.Composer.SetMedalAsync(Target, 15, true, default);
        await client.Composer.SetMedalAsync(Target, 15, false, default);
        await client.Composer.SetColorAsync(Target, 0x010203, default);
        await client.Composer.SetModeAsync(Target, 4, default);
        Assert.Equal(4, handler.RequestCount);

        void Expect(string url, string first, string second) => handler.Queue(async (request, ct) =>
        {
            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.Equal(url, request.RequestUri?.PathAndQuery);
            Assert.NotNull(request.Content);
            string[] fields = (await request.Content.ReadAsStringAsync(ct)).Split('&');
            Assert.Equal(4, fields.Length);
            Assert.Contains(first, fields);
            Assert.Contains(second, fields);
            Assert.Contains("csrf=test-csrf", fields);
            Assert.Contains("csrf_token=test-csrf", fields);
            return ApiHandler.Reply("""{"code":0}""");
        });
    }

    [Fact]
    public async Task PublicStatisticsSupplyTheLikePolicyWithoutASecondRequest()
    {
        ApiHandler handler = new();
        handler.Queue("""
            <script>window.__NEPTUNE_IS_MY_WAIFU__={"roomInfoRes":{"code":0,"data":{
              "room_info":{"room_id":123,"live_status":1},"like_info_v3":{"click_block":true,
              "cooldown":0.35,"report_time_min":5,"report_click_limit":12}}}}</script>
            """);
        using BilibiliClient client = handler.SignedIn();
        await client.GetRoomStatisticsAsync(123, [LiveEventKind.LikeCount], default);
        LikePolicy policy = await client.Composer.GetLikePolicyAsync(Target, default);

        Assert.Equal(new LikePolicy(true, TimeSpan.FromMilliseconds(350), TimeSpan.FromSeconds(5), 12), policy);
        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task APartialProfileKeepsTheLimitButNeverResetsAnExistingStyleOrMedal()
    {
        ApiHandler handler = new();
        handler.Queue("""
            {"code":0,"data":{"info":{"uid":789},"medal":{},"property":{"danmu":{"length":40}}}}
            """);
        using BilibiliClient client = handler.SignedIn();
        Assert.Equal(new ComposerProfile(40), await client.GetComposerProfileAsync(123, 789, default));
    }

    [Fact]
    public async Task MissingLikePermissionsCannotBeTreatedAsAnEnabledButton()
    {
        ApiHandler handler = new();
        handler.Queue("""
            <script>window.__NEPTUNE_IS_MY_WAIFU__={"roomInfoRes":{"code":0,"data":{
              "room_info":{"room_id":123,"live_status":1},"like_info_v3":{"total_likes":500}}}}</script>
            """);
        using BilibiliClient client = handler.SignedIn();
        await Assert.ThrowsAsync<BilibiliException>(() => client.Composer.GetLikePolicyAsync(Target, default));
        Assert.Equal(HttpMethod.Get, Assert.Single(handler.Requests).Method);
    }

    [Fact]
    public async Task InvalidWritesAndWrongOwnerNeverStartARequest()
    {
        ApiHandler handler = new();
        using BilibiliClient client = handler.SignedIn();
        IComposerApi api = client.Composer;

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => api.SetModeAsync(Target, 2, default));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => api.SetColorAsync(Target, -1, default));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => api.LikeAsync(Target, 16, default));
        await Assert.ThrowsAsync<BilibiliException>(() =>
            api.SetMedalAsync(Target with { UserId = 1 }, 22, true, default));
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task RiskChallengeIsNotMistakenForASuccessfulSaveOrRetried()
    {
        ApiHandler handler = new();
        handler.Queue("""{"code":0,"data":{"v_voucher":"challenge"}}""");
        using BilibiliClient client = handler.SignedIn();

        BilibiliException error = await Assert.ThrowsAsync<BilibiliException>(() =>
            client.Composer.SetModeAsync(Target, 4, default));
        Assert.Equal(-352, error.Code);
        Assert.Single(handler.Requests);
    }
}
