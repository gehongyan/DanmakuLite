using System.Text;
using System.Text.Json;
using DanmakuLite.Bilibili.Messages.Senders;
using static DanmakuLite.Bilibili.Api.ApiFields;

namespace DanmakuLite.Bilibili.Messages.Events;

internal static class RoomEventText
{
    internal static string? Score(JsonElement data)
    {
        long? left = Number(Field(data, "init_info"), "votes");
        long? right = Number(Field(data, "match_info"), "votes");
        return left >= 0 && right >= 0 ? $"{left} 比 {right}" : null;
    }

    internal static bool IsMystery(JsonElement value) =>
        Field(value, "is_mystery").ValueKind == JsonValueKind.True || Number(value, "is_mystery") == 1;

    internal static string? Winners(JsonElement list, out string? summary, long? total = null)
    {
        int count = list.ValueKind == JsonValueKind.Array ? list.GetArrayLength() : 0;
        if (total == null || total < count)
        {
            total = count;
        }

        summary = total > 0 ? $"{total} 人中奖" : null;
        if (summary == null)
        {
            return null;
        }

        List<string> names = new(3);
        for (int i = 0; i < Math.Min(3, count); ++i)
        {
            JsonElement user = list[i];
            if (IsMystery(user))
            {
                continue;
            }
            // 新旧红包名单都使用数组的第二项，天选名单则为对象。
            string? name = user.ValueKind == JsonValueKind.Array && user.GetArrayLength() >= 2
                && user[1].ValueKind == JsonValueKind.String
                    ? SenderName.Read(user[1].GetString())
                    : SenderName.Read(Text(user, "uname"));
            if (name != null)
            {
                names.Add(name);
            }
        }
        if (names.Count == 0)
        {
            return summary;
        }

        string suffix = names.Count < total ? $"等 {total} 人" : "";
        return $"{string.Join("、", names)}{suffix}中奖";
    }

    internal static string? Segments(JsonElement parts)
    {
        if (parts.ValueKind != JsonValueKind.Array || parts.GetArrayLength() > 64)
        {
            return null;
        }

        StringBuilder content = new();
        foreach (JsonElement part in parts.EnumerateArray())
        {
            if (Number(part, "type") == 2)
            {
                continue;
            }

            string text = Text(part, "text");
            if (text.Length + content.Length > 512)
            {
                return null;
            }

            content.Append(text);
        }
        return PlainText(content.ToString());
    }

    internal static string? PlainText(string? text) => text?.Replace("<%", "").Replace("%>", "");

    internal static string Join(params string?[] parts) =>
        string.Join(" · ", parts.Where(p => !string.IsNullOrEmpty(p)));

    internal static string? Value(JsonElement parent, string key, int max = 512) => Clean(Text(parent, key), max);

    internal static string? Clean(string? value, int max = 512) =>
        value?.Trim() is { Length: > 0 } text && text.Length <= max && !text.Any(char.IsControl) ? text : null;
}
