using System.Text.Json;
using DanmakuLite.Bilibili.Messages;
using static DanmakuLite.Bilibili.Api.ApiFields;

namespace DanmakuLite.Bilibili.Api;

internal static class MedalReader
{
    internal const int PageSize = 50;

    internal static RoomMedals? ReadRoom(JsonElement data)
    {
        if (data.ValueKind != JsonValueKind.Object
            || !(data.TryGetProperty("curr_show", out _) || data.TryGetProperty("is_weared", out _)
                || data.TryGetProperty("curr_weared_v2", out _) || data.TryGetProperty("curr_weared", out _)))
        {
            return null;
        }

        JsonElement wearing = Field(data, "curr_weared_v2");
        JsonElement legacy = Field(data, "curr_weared");
        bool? hasMedal = Flag(data, "is_weared");
        long wornId = hasMedal == false ? 0 : Number(wearing, "id") ?? Number(legacy, "medal_id") ?? 0;
        long owner = hasMedal == false ? 0 : Number(wearing, "ruid") ?? Number(legacy, "target_id") ?? 0;

        // 明确返回空的 curr_show 表示本房间不展示，不能用账号佩戴的其他灯牌覆盖。
        JsonElement shown = Field(data, "curr_show");
        if (shown.ValueKind != JsonValueKind.Undefined)
        {
            return new RoomMedals(FanMedal.ReadObject(shown, ""), Number(shown, "id") ?? 0, wornId,
                Number(shown, "ruid") ?? 0, owner, hasMedal);
        }

        FanMedal? badge = wornId > 0 || owner > 0 ? FanMedal.ReadObject(wearing, "") ?? ReadLegacy(legacy) : null;
        return new RoomMedals(badge, wornId, wornId, owner, owner, hasMedal);
    }

    internal static bool PrefersRoomMedal(JsonElement data, ComposerTarget target)
    {
        CheckOwner(data, target.UserId);
        JsonElement configs = Field(data, "configs");
        if (configs.ValueKind != JsonValueKind.Object)
        {
            throw BilibiliException.InvalidResponse();
        }

        // 这里只能读取登录账号自己的设置，不能把本人作为主播时的开关应用到其他直播间。
        return Flag(Field(configs, "show_current_anchor_medal"), "status") == true
            || target.UserId == target.AnchorId && Flag(Field(configs, "show_current_room_medal"), "status") == true;
    }

    internal static MedalPage ReadPage(JsonElement data, long userId, MedalCursor cursor)
    {
        CheckOwner(data, userId);
        JsonElement list = Field(data, "list");
        JsonElement special = Field(data, "special_list");
        if (list.ValueKind != JsonValueKind.Array && special.ValueKind != JsonValueKind.Array
            && Number(data, "total_number") != 0)
        {
            throw BilibiliException.InvalidResponse();
        }

        List<OwnedMedal> result = [];
        HashSet<long> seen = [];
        ReadItems(special);
        ReadItems(list);
        return new MedalPage(result, result.Count > 0 ? ReadNext(data, cursor) : null);

        void ReadItems(JsonElement items)
        {
            if (items.ValueKind != JsonValueKind.Array)
            {
                return;
            }

            foreach (JsonElement item in items.EnumerateArray())
            {
                JsonElement medal = Field(item, "medal");
                CheckOwner(medal, userId);
                if (Number(medal, "medal_id") is not (> 0 and var id)
                    || Number(medal, "target_id") is not (> 0 and var anchor))
                {
                    continue;
                }

                JsonElement modern = Field(item, "uinfo_medal");
                FanMedal? badge = Number(modern, "id") == id ? FanMedal.ReadObject(modern, "") : null;
                badge ??= ReadLegacy(medal);
                if (badge != null && seen.Add(id))
                {
                    string name = Text(Field(item, "anchor_info"), "nick_name").Trim();
                    result.Add(new OwnedMedal(id, anchor, name, badge, Flag(medal, "wearing_status") == true));
                }
            }
        }
    }

    private static MedalCursor? ReadNext(JsonElement data, MedalCursor cursor)
    {
        JsonElement info = Field(data, "page_info");
        // 最后一批仍可能携带 has_more=true 和越界的 next_page，先检查总页数。
        if (Flag(info, "has_more") == false || Number(info, "next_page") is not (> 0 and <= int.MaxValue and var next)
            || next <= cursor.Page || Number(info, "total_page") is > 0 and var pages && next > pages
            || Number(data, "total_number") is > 0 and var total && (next - 1) * PageSize >= total)
        {
            return null;
        }

        int? light = Number(info, "next_light_status") is >= 0 and <= int.MaxValue and var value ? (int)value : null;
        return new MedalCursor((int)next, light);
    }

    private static void CheckOwner(JsonElement data, long userId)
    {
        if (Number(data, "uid") is > 0 and var owner && owner != userId)
        {
            throw BilibiliException.FromCode(-101);
        }
    }

    private static bool? Flag(JsonElement data, string name) => Field(data, name).ValueKind switch
    {
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        _ => Number(data, name) switch { 1 => true, 0 => false, _ => null }
    };

    private static FanMedal? ReadLegacy(JsonElement medal) =>
        FanMedal.Create(Text(medal, "medal_name"), Number(medal, "level") ?? 0,
            Number(medal, "guard_level") ?? 0, Text(medal, "guard_icon"),
            Number(medal, "medal_color_start") ?? Number(medal, "medal_color") ?? 0,
            Number(medal, "medal_color_end") ?? 0, Number(medal, "medal_color_border") ?? 0);
}
