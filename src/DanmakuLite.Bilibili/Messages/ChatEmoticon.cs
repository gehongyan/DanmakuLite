using System.Text.Json;
using static DanmakuLite.Bilibili.Api.ApiFields;

namespace DanmakuLite.Bilibili.Messages;

/// <summary>弹幕正文中可替换为图片的表情。</summary>
/// <param name="Label">正文中用于匹配和回退的文字。</param>
/// <param name="Url">已通过地址校验的图片链接。</param>
public sealed record ChatEmoticon(string Label, string Url)
{
    internal static IReadOnlyList<ChatEmoticon>? Read(string body, JsonElement emote, JsonElement details)
    {
        try
        {
            // 独立表情使用整条消息作为替代文字，混排表情按正文中的短码匹配。
            if (ImageUrl(Text(emote, "url")) is { } original)
            {
                return [new(body, original)];
            }

            if (!body.Contains('['))
            {
                return null;
            }

            JsonElement extra = Field(details, "extra");
            if (extra.ValueKind == JsonValueKind.Object)
            {
                return ReadInline(body, extra);
            }

            if (extra.ValueKind != JsonValueKind.String || extra.GetString() is not { Length: > 0 and <= 65536 } json)
            {
                return null;
            }

            using JsonDocument document = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 16 });
            return ReadInline(body, document.RootElement);
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException)
        {
            // 额外字段损坏时保留原弹幕。
            return null;
        }
    }

    // 正文可能包含多个重复短码。只有所有非空白内容都能匹配到平台表情时才算纯表情。
    internal static bool CoversBody(string body, IReadOnlyList<ChatEmoticon>? emoticons)
    {
        if (emoticons is not { Count: > 0 })
        {
            return false;
        }

        ReadOnlySpan<char> remaining = body.AsSpan();
        while (!remaining.IsEmpty)
        {
            int index = 0;
            while (index < emoticons.Count && !remaining.StartsWith(emoticons[index].Label, StringComparison.Ordinal))
            {
                index++;
            }

            if (index == emoticons.Count)
            {
                return false;
            }

            remaining = remaining[emoticons[index].Label.Length..].TrimStart();
        }
        return true;
    }

    private static List<ChatEmoticon>? ReadInline(string body, JsonElement extra)
    {
        JsonElement entries = Field(extra, "emots");
        if (entries.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        List<ChatEmoticon> matches = [];
        foreach (JsonProperty entry in entries.EnumerateObject().Take(64))
        {
            string label = entry.Name;
            if (label.Length is < 3 or > 128 || label[0] != '[' || label[^1] != ']'
                || label.AsSpan(1, label.Length - 2).ContainsAny('[', ']') || label.Any(char.IsControl)
                || !body.Contains(label, StringComparison.Ordinal) || matches.Any(item => item.Label == label))
            {
                continue;
            }

            if (ImageUrl(Text(entry.Value, "url")) is not { } url)
            {
                continue;
            }

            matches.Add(new(label, url));
            if (matches.Count == 16)
            {
                break;
            }
        }
        return matches.Count == 0 ? null : matches;
    }
}
