using System.Text.Json;
using static DanmakuLite.Bilibili.Api.ApiFields;

namespace DanmakuLite.Bilibili.Messages;

// 保留 B 站的 CSS 色值，八位色的最后两位是透明度。
/// <summary>发言者当前佩戴的粉丝牌及平台下发的配色。</summary>
/// <param name="Name">灯牌名。</param>
/// <param name="Level">灯牌等级。</param>
/// <param name="GuardLevel">灯牌所属房间的大航海等级。</param>
/// <param name="GuardIcon">对应大航海等级的图标地址。</param>
/// <param name="ColorStart">背景渐变起始色。</param>
/// <param name="ColorEnd">背景渐变结束色。</param>
/// <param name="ColorBorder">描边色。</param>
/// <param name="ColorText">灯牌文字色。</param>
/// <param name="ColorLevel">等级文字色。</param>
public sealed record FanMedal(string Name, int Level, int GuardLevel = 0, string? GuardIcon = null,
    string? ColorStart = null, string? ColorEnd = null, string? ColorBorder = null,
    string? ColorText = null, string? ColorLevel = null)
{
    internal static FanMedal? Read(JsonElement badge, JsonElement user, long senderId)
    {
        if (Field(user, "anon").ValueKind is JsonValueKind.Object or JsonValueKind.True
            || Field(Field(user, "base"), "is_mystery").ValueKind == JsonValueKind.True)
        {
            return null;
        }

        // 只读取佩戴牌子的舰队信息。当前直播间的身份可能属于另一位主播。
        long? uid = Number(user, "uid");
        JsonElement medal = Field(user, "medal");
        if ((uid is null || uid == senderId) && ReadObject(medal, "") is { } worn)
        {
            // 只有同一块灯牌才能从旧数组补齐档位。明确的 0 也有意义，不能覆盖。
            if (Field(medal, "guard_level").ValueKind is not (JsonValueKind.Undefined or JsonValueKind.Null)
                || badge.ValueKind != JsonValueKind.Array || badge.GetArrayLength() <= 10
                || badge[1].ValueKind != JsonValueKind.String || badge[1].GetString()?.Trim() != worn.Name
                || At(0) != worn.Level)
            {
                return worn;
            }

            long? ruid = Number(medal, "ruid");
            long legacyUid = At(12);
            if (ruid > 0 && legacyUid > 0 && ruid != legacyUid)
            {
                return worn;
            }

            long rank = At(10);
            return rank is >= 1 and <= 3
                ? worn with { GuardLevel = (int)rank, GuardIcon = ImageUrl(Text(medal, "guard_icon")) }
                : worn;
        }

        if (badge.ValueKind == JsonValueKind.Object)
        {
            return ReadObject(badge, "medal_");
        }

        if (badge.ValueKind != JsonValueKind.Array || badge.GetArrayLength() < 2
            || badge[1].ValueKind != JsonValueKind.String)
        {
            return null;
        }

        long At(int index)
        {
            if (index >= badge.GetArrayLength())
            {
                return 0;
            }

            JsonElement field = badge[index];
            if (field.ValueKind == JsonValueKind.Number && field.TryGetInt64(out long number))
            {
                return number;
            }

            return field.ValueKind == JsonValueKind.String && long.TryParse(field.GetString(), out number) ? number : 0;
        }
        long start = At(8);
        return Create(badge[1].GetString(), At(0), At(10), start: start > 0 ? start : At(4),
            end: At(9), border: At(7));
    }

    internal static FanMedal? ReadObject(JsonElement medal, string prefix)
    {
        if (medal.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        return Create(Text(medal, prefix + "name"), Number(medal, prefix + "level") ?? 0,
            Number(medal, "guard_level") ?? 0, Text(medal, "guard_icon"),
            Number(medal, prefix + "color_start") ?? Number(medal, prefix + "color") ?? 0,
            Number(medal, prefix + "color_end") ?? 0, Number(medal, prefix + "color_border") ?? 0,
            Text(medal, "v2_medal_color_start"), Text(medal, "v2_medal_color_end"),
            Text(medal, "v2_medal_color_border"), Text(medal, "v2_medal_color_text"),
            Text(medal, "v2_medal_color_level"));
    }

    internal static FanMedal? Create(string? name, long level, long guard, string? icon = null,
        long start = 0, long end = 0, long border = 0, string? colorStart = null, string? colorEnd = null,
        string? colorBorder = null, string? colorText = null, string? colorLevel = null)
    {
        if (level is <= 0 or > int.MaxValue || name?.Trim() is not { Length: > 0 and <= 24 } label
            || label.Any(char.IsControl))
        {
            return null;
        }

        int rank = guard is >= 1 and <= 3 ? (int)guard : 0;
        return new FanMedal(label, (int)level, rank, rank > 0 && icon != null ? ImageUrl(icon) : null,
            Color(colorStart, start), Color(colorEnd, end), Color(colorBorder, border),
            Color(colorText), Color(colorLevel));
    }

    private static string? Color(string? value, long fallback = 0)
    {
        if (value is { Length: 7 or 9 } && value[0] == '#' && value.Skip(1).All(char.IsAsciiHexDigit))
        {
            return value;
        }

        return fallback is > 0 and <= 0xffffff ? $"#{fallback:X6}" : null;
    }
}
