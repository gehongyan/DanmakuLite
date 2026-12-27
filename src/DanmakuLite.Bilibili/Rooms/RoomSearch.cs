using DanmakuLite.Bilibili.Api;

namespace DanmakuLite.Bilibili.Rooms;

/// <summary>处理选房页的输入和关注列表排序。</summary>
public static class RoomSearch
{
    /// <summary>解析房间号或直播间链接。</summary>
    /// <param name="text">输入的编号或地址。</param>
    /// <param name="id">解析出的正整数房间号。</param>
    /// <returns>输入合法时返回真。</returns>
    public static bool TryParseRoom(string text, out long id)
    {
        id = 0;
        string value = text.Trim();
        if (value.StartsWith("live.bilibili.com/", StringComparison.OrdinalIgnoreCase))
        {
            value = "https://" + value;
        }

        if (Uri.TryCreate(value, UriKind.Absolute, out Uri? uri))
        {
            if (uri.Scheme is not ("https" or "http") || uri.Host != "live.bilibili.com"
                || uri.UserInfo.Length != 0 || !uri.IsDefaultPort)
            {
                return false;
            }

            value = uri.AbsolutePath.Trim('/');
            if (value.StartsWith("blanc/", StringComparison.Ordinal))
            {
                value = value[6..];
            }
        }
        return value.All(char.IsAsciiDigit) && long.TryParse(value, out id) && id > 0;
    }

    /// <summary>按昵称、标题或编号筛选并排序直播间。</summary>
    /// <param name="rooms">可用的直播间。</param>
    /// <param name="query">搜索内容。</param>
    /// <param name="stars">已收藏的房间号。</param>
    /// <param name="recent">从新到旧的访问记录。</param>
    /// <param name="visits">访问次数。</param>
    /// <returns>优先在播、收藏和最近常看的房间序列。</returns>
    public static IEnumerable<Room> Filter(
        IEnumerable<Room> rooms,
        string query,
        IReadOnlySet<long> stars,
        List<long> recent,
        IReadOnlyDictionary<long, int>? visits = null)
    {
        string term = query.Trim();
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
