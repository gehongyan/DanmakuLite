using System.Globalization;
using System.Text.Json;
using static DanmakuLite.Bilibili.Messages.MessageFields;

namespace DanmakuLite.Bilibili.Messages;

/// <summary>随消息下发的身份与装扮，不能用佩戴的粉丝牌或消费等级推断。</summary>
/// <param name="IsRoomAdmin">是否为消息所在房间的房管。</param>
/// <param name="TitleId">佩戴中的头衔编号或旧版别名。</param>
/// <param name="BubbleId">网页气泡编号。零表示未提供。</param>
/// <param name="BubbleColor">网页使用的首个 RGB 底色，缺省时为 null。</param>
public sealed record ChatDecoration(bool IsRoomAdmin, string? TitleId, int BubbleId = 0, int? BubbleColor = null)
{
    internal static ChatDecoration? Read(JsonElement info)
    {
        JsonElement metadata = At(info, 0);
        JsonElement sender = At(info, 2);
        bool admin = Flag(At(sender, 2));
        // info[5][0] 不是佩戴状态，老版气泡类型 info[0][10] 也不是资源编号。
        string? title = Title(At(At(info, 5), 1));
        long raw = Number(At(metadata, 17));
        int bubble = raw is > 0 and <= int.MaxValue ? (int)raw : 0;
        int? color = Color(At(metadata, 11));
        return admin || title != null || bubble != 0 || color != null
            ? new ChatDecoration(admin, title, bubble, color)
            : null;
    }

    internal static ChatDecoration? ReadSuperChat(JsonElement sender)
    {
        bool admin = Flag(Api.ApiFields.Field(sender, "manager"));
        string? title = Title(Api.ApiFields.Field(sender, "title"));
        return admin || title != null ? new ChatDecoration(admin, title) : null;
    }

    private static bool Flag(JsonElement value) => value.ValueKind == JsonValueKind.True || Number(value) == 1;

    private static string? Title(JsonElement field)
    {
        if (Text(field) is not { Length: > 0 and <= 48 } id || id == "0")
        {
            return null;
        }
        foreach (char c in id)
        {
            if (c != '-' && !char.IsAsciiLetterOrDigit(c))
            {
                return null;
            }
        }
        return id;
    }

    private static int? Color(JsonElement field)
    {
        if (Text(field) is not { Length: >= 6 and <= 64 } value)
        {
            return null;
        }

        ReadOnlySpan<char> hex = value.AsSpan();
        int comma = hex.IndexOf(',');
        if (comma >= 0)
        {
            hex = hex[..comma].Trim();
        }
        if (!hex.IsEmpty && hex[0] == '#')
        {
            hex = hex[1..];
        }
        return hex.Length == 6 && int.TryParse(hex, NumberStyles.AllowHexSpecifier,
            CultureInfo.InvariantCulture, out int rgb) ? rgb : null;
    }
}
