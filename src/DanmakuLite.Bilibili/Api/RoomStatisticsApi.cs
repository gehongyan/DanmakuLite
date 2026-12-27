using System.Globalization;
using System.Text.Json;
using DanmakuLite.Bilibili.Messages;
using static DanmakuLite.Bilibili.Api.ApiFields;

namespace DanmakuLite.Bilibili.Api;

internal static class RoomStatisticsApi
{
    internal static async Task<IReadOnlyDictionary<LiveEventKind, string>> FetchAsync(BilibiliTransport transport,
        long roomId, IReadOnlyCollection<LiveEventKind> missing, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        Dictionary<LiveEventKind, string> values = [];
        if (!missing.Any(kind => kind is LiveEventKind.LikeCount or LiveEventKind.Watched
            or LiveEventKind.Followers or LiveEventKind.FanClub))
        {
            return values;
        }

        byte[] page = await transport.ReadPublicRoomAsync(roomId, ct).ConfigureAwait(false);
        ct.ThrowIfCancellationRequested();
        try
        {
            using JsonDocument document = ReadRoomData(page);
            JsonElement reply = Field(document.RootElement, "roomInfoRes");
            JsonElement data = Field(reply, "data");
            JsonElement room = Field(data, "room_info");
            if (Number(reply, "code") != 0 || Number(room, "room_id") != roomId || Number(room, "live_status") != 1)
            {
                return values;
            }

            // room_info.online 是人气值，贡献榜人数也不能直接当作在线人数或高能人数。
            JsonElement likes = Field(data, "like_info_v3");
            if (Field(likes, "count_block").ValueKind != JsonValueKind.True)
            {
                Add(LiveEventKind.LikeCount, Number(likes, "total_likes"));
            }

            JsonElement watched = Field(data, "watched_show");
            if (Field(watched, "switch").ValueKind != JsonValueKind.False)
            {
                Add(LiveEventKind.Watched, Number(watched, "num"));
            }

            JsonElement anchor = Field(data, "anchor_info");
            Add(LiveEventKind.Followers, Number(Field(anchor, "relation_info"), "attention"));
            Add(LiveEventKind.FanClub, Number(Field(anchor, "medal_info"), "fansclub"));
            return values;
        }
        catch (JsonException)
        {
            throw BilibiliException.InvalidResponse();
        }

        void Add(LiveEventKind kind, long? count)
        {
            if (count is >= 0 && missing.Contains(kind))
            {
                values[kind] = count.Value.ToString(CultureInfo.InvariantCulture);
            }
        }
    }

    private static JsonDocument ReadRoomData(ReadOnlySpan<byte> page)
    {
        // 纯 JSON 对象，不执行页面脚本或加载页面引用的资源。
        ReadOnlySpan<byte> marker = "window.__NEPTUNE_IS_MY_WAIFU__"u8;
        int start = page.IndexOf(marker);
        if (start < 0)
        {
            throw BilibiliException.InvalidResponse();
        }

        ReadOnlySpan<byte> assignment = page[(start + marker.Length)..].TrimStart(" \r\n\t"u8);
        if (!assignment.StartsWith("="u8))
        {
            throw BilibiliException.InvalidResponse();
        }

        Utf8JsonReader reader = new(assignment[1..]);
        return JsonDocument.ParseValue(ref reader);
    }
}
