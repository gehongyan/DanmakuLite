using DanmakuLite.Bilibili.Api;

namespace DanmakuLite.Bilibili.Rooms;

public static class RoomSearch
{
    public static bool TryParseRoom(string text, out long id)
    {
        id = 0;
        string value = text.Trim();
        if (value.StartsWith("live.bilibili.com/", StringComparison.OrdinalIgnoreCase))
            value = "https://" + value;
        if (Uri.TryCreate(value, UriKind.Absolute, out var uri))
        {
            if (uri.Scheme is not ("https" or "http") || uri.Host != "live.bilibili.com" ||
                uri.UserInfo.Length != 0 || !uri.IsDefaultPort) return false;
            value = uri.AbsolutePath.Trim('/');
            if (value.StartsWith("blanc/", StringComparison.Ordinal)) value = value[6..];
        }
        return value.All(char.IsAsciiDigit) && long.TryParse(value, out id) && id > 0;
    }

    public static IEnumerable<Room> Filter(IEnumerable<Room> rooms, string query, IReadOnlySet<long> stars, List<long> recent,
        IReadOnlyDictionary<long, int>? visits = null)
    {
        var term = query.Trim();
        return rooms.Where(r => r.Name.Contains(term, StringComparison.OrdinalIgnoreCase)
                || r.Title.Contains(term, StringComparison.OrdinalIgnoreCase)
                || r.RoomId.ToString().Contains(term, StringComparison.Ordinal))
            .OrderByDescending(r => r.IsLive)
            .ThenByDescending(r => stars.Contains(r.RoomId))
            .ThenByDescending(r => recent.Count > 0 && recent[0] == r.RoomId)
            .ThenByDescending(r => visits?.GetValueOrDefault(r.RoomId) ?? 0)
            .ThenBy(r => recent.IndexOf(r.RoomId) is var index && index >= 0 ? index : int.MaxValue);
    }
}
