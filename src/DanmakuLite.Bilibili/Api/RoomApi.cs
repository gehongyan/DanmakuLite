using System.Runtime.CompilerServices;
using System.Text.Json;
using DanmakuLite.Bilibili.Authentication;
using DanmakuLite.Bilibili.Messages.Senders;
using static DanmakuLite.Bilibili.Api.ApiFields;

namespace DanmakuLite.Bilibili.Api;

internal sealed class RoomApi(BilibiliTransport transport)
{
    private const string Base = BilibiliTransport.LiveApi;
    private const string Following = Base + "/xlive/web-ucenter/user/following";
    private const string OnAir = Base + "/xlive/web-ucenter/v1/xfetter/GetWebList?hit_ab=true";

    internal async Task<Room> ResolveAsync(LoginSession session, long roomId, CancellationToken ct)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(roomId);
        JsonElement reply = await transport.RequestAsync(session, $"{Base}/room/v1/Room/get_info?room_id={roomId}", ct)
            .ConfigureAwait(false);
        JsonElement data = Field(reply, "data");
        long id = Number(data, "room_id") ?? 0;
        long uid = Number(data, "uid") ?? 0;
        if (id <= 0 || uid <= 0 || id != roomId && Number(data, "short_id") != roomId)
        {
            throw new BilibiliException(-404, "房间号无效或直播间不存在。");
        }

        JsonElement profile = await transport.RequestAsync(session, $"{Base}/live_user/v1/Master/info?uid={uid}", ct,
            $"https://live.bilibili.com/{id}").ConfigureAwait(false);
        JsonElement owner = Field(Field(profile, "data"), "info");
        if (Number(owner, "uid") != uid || string.IsNullOrWhiteSpace(Text(owner, "uname")))
        {
            throw new BilibiliException(-1, "无法确认该直播间的主播信息。");
        }

        string area = Text(data, "area_name").Trim();
        if (area.Length == 0)
        {
            area = Text(data, "parent_area_name").Trim();
        }

        return new Room(id, uid, Text(owner, "uname"), Text(data, "title").Trim(), Number(data, "live_status") == 1,
            Avatar(owner))
        { Area = area };
    }

    internal async Task<IReadOnlyList<Room>> OnAirAsync(LoginSession session, CancellationToken ct)
    {
        if (!session.IsSignedIn)
        {
            throw BilibiliException.FromCode(-101);
        }

        JsonElement root = await transport.RequestAsync(session, OnAir, ct).ConfigureAwait(false);
        JsonElement data = Field(root, "data");
        JsonElement candidates = Field(data, "rooms");
        if (candidates.ValueKind != JsonValueKind.Array || candidates.GetArrayLength() == 0)
        {
            candidates = Field(data, "list") is { ValueKind: JsonValueKind.Array } list ? list : candidates;
        }

        return ReadPage(candidates, onlyLive: true);
    }

    internal async Task<RoomPage> FollowingPageAsync(LoginSession session, int page, CancellationToken ct)
    {
        const int pageSize = 10;
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(page);
        if (!session.IsSignedIn)
        {
            throw BilibiliException.FromCode(-101);
        }

        ct.ThrowIfCancellationRequested();
        string url = $"{Following}?page={page}&page_size={pageSize}&ignoreRecord=1&hit_ab=true";
        JsonElement root = await transport.RequestAsync(session, url, ct).ConfigureAwait(false);
        JsonElement data = Field(root, "data");
        JsonElement list = Field(data, "list");
        List<Room> items = ReadPage(list, onlyLive: false);
        if (list.ValueKind == JsonValueKind.Null || list.GetArrayLength() == 0)
        {
            return new RoomPage(items, false);
        }

        long? pages = Number(data, "totalPage");
        long? total = Number(data, "totalCount") ?? Number(data, "total");
        bool hasMore = pages.HasValue ? page < pages.Value
            : total.HasValue ? (long)page * pageSize < total.Value
            : list.GetArrayLength() >= pageSize;
        long? liveCount = Number(data, "live_count");
        return new RoomPage(items, hasMore, liveCount is >= 0 and <= int.MaxValue ? (int)liveCount : null);
    }

    internal async IAsyncEnumerable<IReadOnlyList<Room>> PagesAsync(LoginSession session,
        [EnumeratorCancellation] CancellationToken ct)
    {
        HashSet<long> seen = new();
        for (int page = 1; ; page++)
        {
            RoomPage result = await FollowingPageAsync(session, page, ct).ConfigureAwait(false);
            Room[] items = result.Items.Where(room => seen.Add(room.RoomId)).ToArray();
            if (items.Length == 0)
            {
                yield break;
            }

            yield return items;

            if (!result.HasMore)
            {
                yield break;
            }

            await Task.Delay(300, ct).ConfigureAwait(false);
        }
    }

    private static List<Room> ReadPage(JsonElement list, bool onlyLive)
    {
        List<Room> result = [];
        if (list.ValueKind == JsonValueKind.Null)
        {
            return result;
        }

        if (list.ValueKind != JsonValueKind.Array)
        {
            throw BilibiliException.InvalidResponse();
        }

        HashSet<long> seen = new();
        foreach (JsonElement item in list.EnumerateArray())
        {
            long roomId = Number(item, "room_id") ?? 0;
            if (roomId <= 0)
            {
                roomId = Number(item, "roomid") ?? 0;
            }

            long uid = Number(item, "uid") ?? 0;
            bool live = Number(item, "live_status") == 1;
            if (roomId <= 0 || uid <= 0 || onlyLive && !live || !seen.Add(roomId))
            {
                continue;
            }

            string name = Text(item, "uname");
            if (string.IsNullOrWhiteSpace(name))
            {
                name = Text(item, "nickname");
            }
            else if (SenderName.IsAbbreviated(name) && !SenderInfo.IsHidden(item))
            {
                name = SenderName.Complete(name, Text(item, "nickname"));
            }

            result.Add(new Room(roomId, uid, name, Text(item, "title"), live, Avatar(item)));
        }
        return result;
    }
}
