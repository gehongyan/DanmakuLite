using System.Globalization;
using System.Text.Json;
using ProtoBuf;
using static DanmakuLite.Bilibili.Api.ApiFields;

namespace DanmakuLite.Bilibili.Messages.Events;

internal static class RoomStatisticReader
{
    internal static void Read(string command, JsonElement data, DateTimeOffset now, Action<LiveMessage> publish)
    {
        void Emit(LiveEventKind kind, string? text)
        {
            if (text != null) publish(new LiveMessage(MessageKind.Statistic, "", text, now) { Event = kind });
        }

        void EmitRank(IReadOnlyList<RankEntry>? ranking)
        {
            if (ranking == null) return;
            string first = ranking.Count == 0 ? "暂无" : ranking[0].Name;
            publish(new LiveMessage(MessageKind.Statistic, "", first, now) { Event = LiveEventKind.Rank, Ranking = ranking });
        }

        switch (command)
        {
            case "WATCHED_CHANGE":
                Emit(LiveEventKind.Watched, Counter(data, "num", "text_small"));
                break;
            case "LIKE_INFO_V3_UPDATE":
                Emit(LiveEventKind.LikeCount, Counter(data, "click_count"));
                break;
            case "ONLINE_RANK_COUNT":
                // 两个字段并不等价。部分推送只有高能人数，不应清空或替换在线人数。
                Emit(LiveEventKind.HighEnergy, Counter(data, "count", "count_text"));
                Emit(LiveEventKind.Online, Counter(data, "online_count", "online_count_text"));
                break;
            case "ONLINE_RANK_V2":
                var users = Field(data, "online_list");
                EmitRank(Ranking(users.ValueKind == JsonValueKind.Array ? users : Field(data, "list")));
                break;
            case "ONLINE_RANK_V3":
                EmitRank(Ranking(Text(data, "pb")));
                break;
            case "ROOM_REAL_TIME_MESSAGE_UPDATE":
            case "ROOM_REAL_TIME_MESSAGE_UPDATE_V2":
                Emit(LiveEventKind.Followers, Counter(data, "fans"));
                Emit(LiveEventKind.FanClub, Counter(data, "fans_club"));
                break;
        }
    }

    private static string? Counter(JsonElement data, string field, string? displayField = null)
    {
        if (displayField != null && Text(data, displayField).Trim() is { Length: > 0 and <= 24 } value &&
            value.Any(char.IsAsciiDigit) && value.All(c => char.IsAsciiDigit(c) || c is '.' or ',' or '+' or '万' or '亿'))
            return value;
        return Number(data, field) is >= 0 and long count ? count.ToString(CultureInfo.InvariantCulture) : null;
    }

    private static IReadOnlyList<RankEntry>? Ranking(JsonElement users)
    {
        if (users.ValueKind != JsonValueKind.Array) return null;
        if (users.GetArrayLength() == 0) return [];
        return Snapshot(users.EnumerateArray().Select(user =>
            (Number(user, "rank") ?? 0, (string?)Text(user, "uname"), SenderInfo.IsHidden(user))));
    }

    private static IReadOnlyList<RankEntry>? Ranking(string encoded)
    {
        if (encoded.Length is 0 or > 131072) return null;
        try
        {
            var rank = Serializer.Deserialize<OnlineRankBroadcast>(Convert.FromBase64String(encoded).AsSpan());
            if (rank.Users.Count == 0) return rank.Type == "online_rank" ? [] : null;
            return Snapshot(rank.Users.Select(user => ((long)user.Rank, user.Name, user.IsMystery)));
        }
        catch (Exception error) when (error is FormatException or IOException or ProtoException or OverflowException
            or ArgumentException or InvalidOperationException)
        {
            return null;
        }
    }

    private static IReadOnlyList<RankEntry>? Snapshot(IEnumerable<(long Rank, string? Name, bool Hidden)> users)
    {
        // 名次可能乱序或有缺口。重复项优先保留匿名标识，不能用其他条目补全昵称。
        var names = new string?[RankEntry.MaxRank];
        foreach (var (rank, name, hidden) in users)
        {
            if (rank is < 1 or > RankEntry.MaxRank) continue;
            int index = (int)rank - 1;
            if (hidden) names[index] = "神秘人";
            else names[index] ??= DisplayName(name);
        }
        // 非空推送缺失有效榜首时忽略本次数据，避免损坏的推送清空旧榜单。
        if (names[0] == null) return null;
        List<RankEntry> ranking = [];
        for (int i = 0; i < names.Length; i++)
            if (names[i] is { } name) ranking.Add(new(i + 1, name));
        return ranking.AsReadOnly();
    }

    private static string? DisplayName(string? name) =>
        name?.Trim() is { Length: > 0 and <= 64 } label && !label.Any(char.IsControl) ? label : null;
}
