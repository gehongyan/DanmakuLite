using System.Collections.ObjectModel;
using System.Globalization;
using System.Text.Json;
using DanmakuLite.Bilibili.Messages.Senders;
using static DanmakuLite.Bilibili.Api.ApiFields;

namespace DanmakuLite.Bilibili.Messages.Events;

internal static class RoomStatisticReader
{
    internal static void Read(string command, JsonElement data, DateTimeOffset now, Action<LiveMessage> publish)
    {
        void Emit(LiveEventKind kind, string? text)
        {
            if (text != null)
            {
                publish(new LiveMessage(MessageKind.Statistic, "", text, now) { Event = kind });
            }
        }

        void EmitRank(IReadOnlyList<RankEntry>? ranking)
        {
            if (ranking == null)
            {
                return;
            }

            string first = ranking.Count == 0 ? "暂无" : ranking[0].Name;
            publish(new LiveMessage(MessageKind.Statistic, "", first, now)
            {
                Event = LiveEventKind.Rank,
                Ranking = ranking
            });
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
                JsonElement users = Field(data, "online_list");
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
        if (displayField != null && Text(data, displayField).Trim() is { Length: > 0 and <= 24 } value
            && value.Any(char.IsAsciiDigit)
            && value.All(c => char.IsAsciiDigit(c) || c is '.' or ',' or '+' or '万' or '亿'))
        {
            return value;
        }

        return Number(data, field) is { } count && count >= 0 ? count.ToString(CultureInfo.InvariantCulture) : null;
    }

    private static ReadOnlyCollection<RankEntry>? Ranking(JsonElement users)
    {
        if (users.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        if (users.GetArrayLength() == 0)
        {
            return ReadOnlyCollection<RankEntry>.Empty;
        }

        return Snapshot(users.EnumerateArray().Select(user =>
            (Number(user, "rank") ?? 0, (string?)SenderName.FromRank(user, "uname"), SenderInfo.IsHiddenRankUser(user),
                Number(user, "score"))));
    }

    private static ReadOnlyCollection<RankEntry>? Ranking(string encoded)
    {
        OnlineRankBroadcast? rank = ProtobufPayload.Decode<OnlineRankBroadcast>(encoded);
        if (rank == null)
        {
            return null;
        }

        if (rank.Users.Count == 0)
        {
            return rank.Type == "online_rank" ? ReadOnlyCollection<RankEntry>.Empty : null;
        }

        return Snapshot(rank.Users.Select(user =>
        {
            bool hidden = user.IsMystery || user.Profile?.Base?.IsMystery == true || user.Profile?.Anonymous != null;
            long? score = long.TryParse(user.Score, NumberStyles.None, CultureInfo.InvariantCulture, out long value)
                ? value : null;
            string name = SenderName.FromProfile(user.Name ?? "", user.Profile, user.UserId, hidden);
            return ((long)user.Rank, (string?)name, hidden, score);
        }));
    }

    private static ReadOnlyCollection<RankEntry>? Snapshot(
        IEnumerable<(long Rank, string? Name, bool Hidden, long? Score)> users)
    {
        // 名次可能乱序或有缺口。重复项优先保留匿名标识，不能用其他条目补全昵称。
        RankEntry?[] entries = new RankEntry?[RankEntry.MaxRank];
        foreach ((long rank, string? name, bool hidden, long? score) in users)
        {
            if (rank is < 1 or > RankEntry.MaxRank)
            {
                continue;
            }

            int index = (int)rank - 1;
            string? label = hidden ? "神秘人" : SenderName.Read(name);
            if (label != null && (hidden || entries[index] == null))
            {
                entries[index] = new RankEntry((int)rank, label) { Score = score is >= 0 ? score : null };
            }
        }
        // 非空推送缺失有效榜首时忽略本次数据，避免损坏的推送清空旧榜单。
        if (entries[0] == null)
        {
            return null;
        }

        return Array.AsReadOnly(entries.OfType<RankEntry>().ToArray());
    }
}
