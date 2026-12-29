using System.Text.Json;
using static DanmakuLite.Bilibili.Api.ApiFields;

namespace DanmakuLite.Bilibili.Messages.Senders;

// 进场特效文案可能只带前几个字。只补齐有明确省略号的公开昵称，不把打码、别名或空名当作缩写。
internal static class SenderName
{
    // 和消息正文使用相同的异常载荷保护，展示宽度由客户端排版决定。
    internal const int MaxLength = 512;

    internal static string? Read(string? value)
    {
        if (value?.Trim() is not { Length: > 0 and <= MaxLength } name)
        {
            return null;
        }

        foreach (char character in name)
        {
            if (char.IsControl(character))
            {
                return null;
            }
        }
        return name;
    }

    internal static bool IsAbbreviated(string name) =>
        name.EndsWith('…') || name.EndsWith("...", StringComparison.Ordinal);

    internal static string Complete(string name, string? candidate)
    {
        if (!IsAbbreviated(name) || Read(candidate) is not { } full
            || IsAbbreviated(full) || name.Contains('*') || full.Contains('*'))
        {
            return name;
        }

        ReadOnlySpan<char> prefix = name.EndsWith('…')
            ? name.AsSpan().TrimEnd('…') : name.AsSpan()[..^3];
        return !prefix.IsEmpty && full.Length > prefix.Length
            && full.AsSpan().StartsWith(prefix, StringComparison.Ordinal) ? full : name;
    }

    internal static string FromProfile(string name, JsonElement user, long uid, bool anonymous)
    {
        if (anonymous || !IsAbbreviated(name) || uid <= 0 || Number(user, "uid") != uid)
        {
            return name;
        }

        return Complete(name, Text(Field(user, "base"), "name"));
    }

    internal static string FromProfile(string name, SenderProfile? user, long uid, bool anonymous)
    {
        if (anonymous || !IsAbbreviated(name) || uid <= 0 || user?.UserId != uid)
        {
            return name;
        }

        return Complete(name, user.Base?.Name);
    }

    internal static string FromRank(JsonElement row, string field)
    {
        string name = Text(row, field);
        return IsAbbreviated(name)
            ? FromProfile(name, Field(row, "uinfo"), Number(row, "uid") ?? 0, SenderInfo.IsHiddenRankUser(row))
            : name;
    }
}
