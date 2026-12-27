using System.Text.Json;
using static DanmakuLite.Bilibili.Api.ApiFields;

namespace DanmakuLite.Bilibili.Messages;

// 只认发送者的荣耀等级。用户经验、粉丝牌、大航海和礼物金额都不能推算此值。
internal readonly record struct SenderInfo(bool IsAnonymous, int WealthLevel)
{
    internal static SenderInfo Read(JsonElement data, JsonElement user, long senderId, long? legacyLevel = null)
    {
        if (IsHidden(data) || IsHidden(user) || IsHidden(Field(user, "base"))) return new(true, 0);
        if (senderId <= 0 || Field(user, "uid").ValueKind is not (JsonValueKind.Undefined or JsonValueKind.Null)
            && Number(user, "uid") != senderId) return default;

        var wealth = Field(user, "wealth");
        var level = Field(wealth, "level").ValueKind is JsonValueKind.Undefined or JsonValueKind.Null
            ? legacyLevel : Number(wealth, "level");
        return new(false, ValidLevel(level));
    }

    internal static SenderInfo ReadProto(JsonElement data, SenderProfile? user, long senderId)
    {
        if (IsHidden(data) || user?.Base?.IsMystery == true || user?.Anonymous != null) return new(true, 0);
        if (senderId <= 0 || user?.UserId is { } uid && uid != senderId) return default;
        return new(false, ValidLevel(user?.Wealth?.Level));
    }

    internal static bool IsHidden(JsonElement value) =>
        Field(value, "anon").ValueKind is JsonValueKind.Object or JsonValueKind.True ||
        Field(value, "is_mystery").ValueKind == JsonValueKind.True || Number(value, "is_mystery") == 1;

    private static int ValidLevel(long? level) => level is > 0 and <= 999 ? (int)level : 0;
}
