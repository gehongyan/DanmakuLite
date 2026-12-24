using System.Text.Json;
using static DanmakuLite.Bilibili.Api.ApiFields;

namespace DanmakuLite.Bilibili.Api;

public sealed class LiveEmoticon(string package, string name, string unique, string? url,
    long packageId = 0, bool isPersonal = false, string? packageCover = null,
    EmoticonCategory category = EmoticonCategory.General)
{
    public string Package { get; internal set; } = package;
    public long PackageId { get; } = packageId;
    public EmoticonCategory Category { get; } = isPersonal ? EmoticonCategory.Personal : category;
    public bool IsPersonal => Category == EmoticonCategory.Personal;
    public string? PackageCover { get; } = packageCover;
    public string Name { get; } = name;
    public string Unique { get; } = unique;
    public string? Url { get; } = url;
    internal long RoomId { get; private init; }
    internal object? SessionKey { get; private init; }

    internal static IReadOnlyList<LiveEmoticon> ReadList(JsonElement packages, long roomId, object sessionKey)
    {
        if (packages.ValueKind == JsonValueKind.Null) return [];
        if (packages.ValueKind != JsonValueKind.Array) throw BilibiliException.InvalidResponse();

        List<LiveEmoticon> result = [];
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var group in packages.EnumerateArray())
        {
            var items = Field(group, "emoticons");
            if (items.ValueKind != JsonValueKind.Array) continue;
            long? type = Number(group, "pkg_type");
            if (type == 3) continue; // 小黄脸是插入文字的短码，不走独立表情弹幕发送接口。
            // 充电和装扮可能使用相同的 upower_ 前缀，必须按接口的包类型区分。
            var category = type switch
            {
                2 => EmoticonCategory.Room,
                4 => EmoticonCategory.Charge,
                5 => EmoticonCategory.Personal,
                _ => EmoticonCategory.General
            };
            bool personal = category == EmoticonCategory.Personal;
            long packageId = Number(group, "pkg_id") ?? 0;
            if (personal && packageId <= 0) continue;
            if (category is EmoticonCategory.Personal or EmoticonCategory.Charge && Number(group, "pkg_perm") == 0) continue;
            string? cover = personal ? ImageUrl(Text(group, "current_cover")) : null;
            string title = Text(group, "pkg_name").Trim();
            if (title.Length is 0 or > 64 || title.Any(char.IsControl)) title = "直播表情";
            if (personal) title = $"{title} · {packageId}";
            foreach (var item in items.EnumerateArray())
            {
                // 即使同属一个包，也可能有单独的粉丝牌、舰长等解锁条件。
                if (Number(item, "perm") != 1) continue;
                string id = Text(item, "emoticon_unique");
                string label = Text(item, "emoji").Trim();
                // 装扮表情的标识可能含空格。交给 FormUrlEncodedContent 按原值编码。
                if (id.Length > 256 || string.IsNullOrWhiteSpace(id) || id.Any(char.IsControl) ||
                    label.Length is 0 or > 128 || label.Any(char.IsControl) || !seen.Add(id)) continue;

                var itemCategory = type == null && id.StartsWith("room_", StringComparison.Ordinal)
                    ? EmoticonCategory.Room : category;
                result.Add(new LiveEmoticon(title, label, id, ImageUrl(Text(item, "url")), packageId,
                    packageCover: cover, category: itemCategory)
                {
                    RoomId = roomId,
                    SessionKey = sessionKey
                });
            }
        }
        return result;
    }
}
