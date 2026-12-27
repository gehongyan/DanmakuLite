using System.Text.Json;
using static DanmakuLite.Bilibili.Api.ApiFields;

namespace DanmakuLite.Bilibili.Messages.Senders;

// 只认发送者的荣耀等级。用户经验、粉丝牌、大航海和礼物金额都不能推算此值。
internal readonly record struct SenderInfo(bool IsAnonymous, int WealthLevel)
{
    // 佩戴的灯牌可能属于其他主播，只用当前房间的身份字段。
    internal int ReadGuardLevel(JsonElement user, long senderId, long? legacy)
    {
        if (IsAnonymous)
        {
            return 0;
        }

        long? profileId = Number(user, "uid");
        long? level = profileId == null || profileId == senderId ? Number(Field(user, "guard"), "level") : null;
        return (level ?? legacy) is >= 1 and <= 3 and var rank ? (int)rank : 0;
    }

    internal static SenderInfo Read(JsonElement data, JsonElement user, long senderId, long? legacyLevel = null)
    {
        if (IsHidden(data) || IsHidden(user) || IsHidden(Field(user, "base")))
        {
            return new(true, 0);
        }

        if (senderId <= 0 || Field(user, "uid").ValueKind is not (JsonValueKind.Undefined or JsonValueKind.Null)
            && Number(user, "uid") != senderId)
        {
            return default;
        }

        JsonElement wealth = Field(user, "wealth");
        long? level = Field(wealth, "level").ValueKind is JsonValueKind.Undefined or JsonValueKind.Null
            ? legacyLevel : Number(wealth, "level");
        return new(false, ValidLevel(level));
    }

    internal static SenderInfo ReadProto(JsonElement data, SenderProfile? user, long senderId)
    {
        if (IsHidden(data) || user?.Base?.IsMystery == true || user?.Anonymous != null)
        {
            return new(true, 0);
        }

        if (user == null || !user.BelongsTo(senderId))
        {
            return default;
        }

        return new(false, ValidLevel(user.Wealth?.Level));
    }

    internal static bool IsHiddenRankUser(JsonElement item)
    {
        JsonElement user = Field(item, "uinfo");
        return IsHidden(item) || IsHidden(user) || IsHidden(Field(user, "base"));
    }

    internal static bool IsHidden(JsonElement value) =>
        Field(value, "anon").ValueKind is JsonValueKind.Object or JsonValueKind.True
        || Field(value, "is_mystery").ValueKind == JsonValueKind.True || Number(value, "is_mystery") == 1;

    private static int ValidLevel(long? level) => level is > 0 and <= 999 ? (int)level : 0;
}
