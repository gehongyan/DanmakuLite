using System.Text.Json;
using DanmakuLite.Bilibili.Messages;
using DanmakuLite.Bilibili.Messages.Senders;
using static DanmakuLite.Bilibili.Api.ApiFields;

namespace DanmakuLite.Bilibili.Api;

internal static class RoomRankReader
{
    internal static RoomRankPage Read(JsonElement data, RoomRankKind kind, int page)
    {
        SortedDictionary<int, RankEntry> rows = [];
        if (kind == RoomRankKind.Audience)
        {
            if (Text(data, "v_voucher").Length != 0)
            {
                throw BilibiliException.FromCode(-352);
            }

            long? count = NonNegative(data, "count");
            AddRows(rows, Field(data, "item"), kind, optional: count == 0);
            return new RoomRankPage(Unique(rows), count, false);
        }

        JsonElement info = Field(data, "info");
        long? total = NonNegative(info, "num");
        long? pages = NonNegative(info, "page");
        if (total == null || pages == null || Number(info, "now") is { } current && current != page && total > 0)
        {
            throw BilibiliException.InvalidResponse();
        }

        // 每页都带 top3，extop 还可能重复展示榜首。仅在第一页合入前三名。
        if (page == 1)
        {
            AddRows(rows, Field(data, "top3"), kind, optional: true);
        }

        AddRows(rows, Field(data, "list"), kind, optional: total <= 3);
        IReadOnlyList<RankEntry> members = Unique(rows);
        return new RoomRankPage(members, total, members.Count != 0 && page < pages);
    }

    private static void AddRows(
        SortedDictionary<int, RankEntry> rows,
        JsonElement entries,
        RoomRankKind kind,
        bool optional)
    {
        if (optional && entries.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
        {
            return;
        }

        if (entries.ValueKind != JsonValueKind.Array || entries.GetArrayLength() > RankEntry.MaxRank)
        {
            throw BilibiliException.InvalidResponse();
        }

        bool audience = kind == RoomRankKind.Audience;
        foreach (JsonElement entry in entries.EnumerateArray())
        {
            if (Number(entry, "rank") is not (> 0 and <= int.MaxValue and var number)
                || audience && number > RankEntry.MaxRank)
            {
                continue;
            }

            int rank = (int)number;
            JsonElement user = Field(entry, "uinfo");
            bool hidden = SenderInfo.IsHiddenRankUser(entry);
            string? name = hidden ? "神秘人" : SenderName.Read(
                audience ? SenderName.FromRank(entry, "name") : Text(Field(user, "base"), "name"));
            if (name == null || !hidden && rows.ContainsKey(rank))
            {
                continue;
            }

            long id = audience ? Number(entry, "uid") ?? 0 : Number(user, "uid") ?? 0;
            long? guard = audience ? Number(entry, "guard_level") : Number(Field(user, "guard"), "level");
            rows[rank] = new RankEntry(rank, name)
            {
                UserId = !hidden && id > 0 ? id : 0,
                GuardLevel = !hidden && guard is >= 1 and <= 3 ? (int)guard : 0,
                Score = NonNegative(entry, "score"),
                AccompanyDays = kind == RoomRankKind.GuardAccompany ? NonNegative(entry, "accompany") : null
            };
        }
    }

    private static IReadOnlyList<RankEntry> Unique(SortedDictionary<int, RankEntry> rows)
    {
        HashSet<long> seen = [];
        return rows.Values.Where(row => row.UserId == 0 || seen.Add(row.UserId)).ToList().AsReadOnly();
    }

    private static long? NonNegative(JsonElement value, string key) =>
        Number(value, key) is >= 0 and var number ? number : null;
}
