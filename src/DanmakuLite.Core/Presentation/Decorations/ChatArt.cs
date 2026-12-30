using System.Globalization;
using System.IO;

namespace DanmakuLite.Presentation;

// 只解析随包发布的公开索引。消息中的字符串不能作为外部地址，图片由两端已有的 CDN 缓存按需加载。
internal static class ChatArt
{
    private const string BaseUrl = "https://i0.hdslb.com/bfs/";
    private static readonly Lazy<Dictionary<string, ChatTitle>> Titles = new(ReadTitles);
    private static readonly Lazy<Dictionary<int, string>> Bubbles = new(ReadBubbles);

    internal static ChatTitle? Title(string? id) =>
        string.IsNullOrEmpty(id) ? null : Titles.Value.GetValueOrDefault(id);

    internal static string? Bubble(int id) => id <= 0 ? null : Bubbles.Value.GetValueOrDefault(id);

    private static Dictionary<string, ChatTitle> ReadTitles()
    {
        Dictionary<string, ChatTitle> titles = new(StringComparer.Ordinal);
        foreach (string[] fields in Rows("DanmakuLite.Titles"))
        {
            if (fields is not [var id, var alias, var size, var name, var path]
                || !int.TryParse(size, NumberStyles.None, CultureInfo.InvariantCulture, out int width)
                || width is < 16 or > 100)
            {
                continue;
            }

            ChatTitle title = new(name, width, BaseUrl + path);
            titles[id] = title;
            if (alias.Length > 0)
            {
                titles[alias] = title;
            }
        }
        return titles;
    }

    private static Dictionary<int, string> ReadBubbles()
    {
        Dictionary<int, string> bubbles = [];
        foreach (string[] fields in Rows("DanmakuLite.Bubbles"))
        {
            if (fields is [var key, var path] && int.TryParse(key, NumberStyles.None,
                CultureInfo.InvariantCulture, out int id))
            {
                bubbles[id] = BaseUrl + path;
            }
        }
        return bubbles;
    }

    private static IEnumerable<string[]> Rows(string name)
    {
        using Stream? stream = typeof(ChatArt).Assembly.GetManifestResourceStream(name);
        if (stream == null)
        {
            yield break;
        }
        using StreamReader reader = new(stream);
        while (reader.ReadLine() is { } line)
        {
            yield return line.Split('\t');
        }
    }
}
