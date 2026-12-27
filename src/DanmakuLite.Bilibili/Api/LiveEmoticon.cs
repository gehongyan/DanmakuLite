using System.Text.Json;
using static DanmakuLite.Bilibili.Api.ApiFields;

namespace DanmakuLite.Bilibili.Api;

/// <summary>一条可作为独立弹幕发送的直播表情。</summary>
/// <param name="package">包名。</param>
/// <param name="name">替代文字。</param>
/// <param name="unique">平台发送标识。</param>
/// <param name="url">表情图片地址。</param>
/// <param name="packageId">表情包编号。</param>
/// <param name="isPersonal">是否为个人装扮。</param>
/// <param name="packageCover">个人装扮包封面。</param>
/// <param name="category">表情包来源。</param>
public sealed class LiveEmoticon(string package, string name, string unique, string? url,
    long packageId = 0, bool isPersonal = false, string? packageCover = null,
    EmoticonCategory category = EmoticonCategory.General)
{
    /// <summary>表情包名称，装扮包可在补齐信息后更新。</summary>
    public string Package { get; internal set; } = package;
    /// <summary>表情包编号。</summary>
    public long PackageId { get; } = packageId;
    /// <summary>所属表情分类。</summary>
    public EmoticonCategory Category { get; } = isPersonal ? EmoticonCategory.Personal : category;
    /// <summary>是否为登录用户的个人装扮表情。</summary>
    public bool IsPersonal => Category == EmoticonCategory.Personal;
    /// <summary>表情包封面地址。</summary>
    public string? PackageCover { get; } = packageCover;
    /// <summary>图片不可用时展示的文字。</summary>
    public string Name { get; } = name;
    /// <summary>发送时原样使用的平台表情标识。</summary>
    public string Unique { get; } = unique;
    /// <summary>表情图片地址。</summary>
    public string? Url { get; } = url;
    internal long RoomId { get; private init; }
    internal object? SessionKey { get; private init; }

    internal static IReadOnlyList<LiveEmoticon> ReadList(JsonElement packages, long roomId, object sessionKey)
    {
        if (packages.ValueKind == JsonValueKind.Null)
        {
            return [];
        }

        if (packages.ValueKind != JsonValueKind.Array)
        {
            throw BilibiliException.InvalidResponse();
        }

        List<LiveEmoticon> result = [];
        HashSet<string> seen = new(StringComparer.Ordinal);
        foreach (JsonElement group in packages.EnumerateArray())
        {
            JsonElement items = Field(group, "emoticons");
            if (items.ValueKind != JsonValueKind.Array)
            {
                continue;
            }

            long? type = Number(group, "pkg_type");
            if (type == 3)
            {
                continue; // 小黄脸是插入文字的短码，不走独立表情弹幕发送接口。
            }
            // 充电和装扮可能使用相同的 upower_ 前缀，必须按接口的包类型区分。
            EmoticonCategory category = type switch
            {
                2 => EmoticonCategory.Room,
                4 => EmoticonCategory.Charge,
                5 => EmoticonCategory.Personal,
                _ => EmoticonCategory.General
            };
            bool personal = category == EmoticonCategory.Personal;
            long packageId = Number(group, "pkg_id") ?? 0;
            if (personal && packageId <= 0)
            {
                continue;
            }

            if (category is EmoticonCategory.Personal or EmoticonCategory.Charge && Number(group, "pkg_perm") == 0)
            {
                continue;
            }

            string? cover = personal ? ImageUrl(Text(group, "current_cover")) : null;
            string title = Text(group, "pkg_name").Trim();
            if (title.Length is 0 or > 64 || title.Any(char.IsControl))
            {
                title = "直播表情";
            }

            if (personal)
            {
                title = $"{title} · {packageId}";
            }

            foreach (JsonElement item in items.EnumerateArray())
            {
                // 即使同属一个包，也可能有单独的粉丝牌、舰长等解锁条件。
                if (Number(item, "perm") != 1)
                {
                    continue;
                }

                string id = Text(item, "emoticon_unique");
                string label = Text(item, "emoji").Trim();
                // 装扮表情的标识可能含空格。交给 FormUrlEncodedContent 按原值编码。
                if (id.Length > 256 || string.IsNullOrWhiteSpace(id) || id.Any(char.IsControl) ||
                    label.Length is 0 or > 128 || label.Any(char.IsControl) || !seen.Add(id))
                {
                    continue;
                }

                EmoticonCategory itemCategory = type == null && id.StartsWith("room_", StringComparison.Ordinal)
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
