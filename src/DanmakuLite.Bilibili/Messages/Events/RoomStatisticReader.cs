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
                Emit(LiveEventKind.Rank, FirstPlace(users.ValueKind == JsonValueKind.Array ? users : Field(data, "list")));
                break;
            case "ONLINE_RANK_V3":
                Emit(LiveEventKind.Rank, FirstPlace(Text(data, "pb")));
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

    private static string? FirstPlace(JsonElement users)
    {
        if (users.ValueKind != JsonValueKind.Array) return null;
        if (users.GetArrayLength() == 0) return "暂无";
        foreach (var user in users.EnumerateArray())
        {
            if (Number(user, "rank") != 1) continue;
            return Field(user, "is_mystery").ValueKind == JsonValueKind.True || Number(user, "is_mystery") == 1
                ? "神秘人" : DisplayName(Text(user, "uname"));
        }
        return null;
    }

    private static string? FirstPlace(string encoded)
    {
        if (encoded.Length is 0 or > 131072) return null;
        try
        {
            var rank = Serializer.Deserialize<OnlineRankBroadcast>(Convert.FromBase64String(encoded).AsSpan());
            var user = rank.Users.FirstOrDefault(u => u.Rank == 1);
            if (user == null) return rank.Users.Count == 0 && rank.Type == "online_rank" ? "暂无" : null;
            return user.IsMystery ? "神秘人" : DisplayName(user.Name);
        }
        catch (Exception error) when (error is FormatException or IOException or ProtoException or OverflowException
            or ArgumentException or InvalidOperationException)
        {
            return null;
        }
    }

    private static string? DisplayName(string? name) =>
        name?.Trim() is { Length: > 0 and <= 64 } label && !label.Any(char.IsControl) ? label : null;
}
