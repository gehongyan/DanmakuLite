using System.Collections.Concurrent;
using System.Text.Json;
using DanmakuLite.Bilibili.Authentication;
using static DanmakuLite.Bilibili.Api.ApiFields;

namespace DanmakuLite.Bilibili.Api;

internal static class EmoticonPackages
{
    internal static async Task ResolveNamesAsync(BilibiliTransport transport, LoginSession session,
        IReadOnlyList<LiveEmoticon> items, string referer, CancellationToken ct)
    {
        // 直播接口为多个装扮包返回同一个通用名称。只补全包名，能否使用始终以本次直播间响应为准。
        ConcurrentDictionary<long, string> names = session.EmoticonPackageNames;
        ILookup<long, LiveEmoticon> packs = items.Where(item => item.IsPersonal).ToLookup(item => item.PackageId);
        if (packs.Count == 0)
        {
            return;
        }

        IEnumerable<long> missing = packs.Select(group => group.Key).Where(id => !names.ContainsKey(id));
        using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(4));
        try
        {
            foreach (long[] ids in missing.Chunk(50))
            {
                string url = "https://api.bilibili.com/x/emote/package?business=reply&ids=" + string.Join(",", ids);
                JsonElement reply = await transport.RequestAsync(session, url, timeout.Token, referer)
                    .ConfigureAwait(false);
                JsonElement packages = Field(Field(reply, "data"), "packages");
                if (packages.ValueKind != JsonValueKind.Array)
                {
                    continue;
                }

                foreach (JsonElement package in packages.EnumerateArray())
                {
                    if (Number(package, "id") is not { } id || !ids.Contains(id))
                    {
                        continue;
                    }

                    string title = Text(package, "text").Trim();
                    if (title.Length is > 0 and <= 128 && !title.Any(char.IsControl))
                    {
                        names.TryAdd(id, title);
                    }
                }
            }
        }
        catch (Exception error)
            when (error is BilibiliException or HttpRequestException or IOException or OperationCanceledException)
        {
            // 名称查询失败时仍可通过封面和包号选择表情。
            ct.ThrowIfCancellationRequested();
        }
        foreach (IGrouping<long, LiveEmoticon> group in packs)
        {
            if (names.TryGetValue(group.Key, out string? name))
            {
                foreach (LiveEmoticon? item in group)
                {
                    item.Package = name;
                }
            }
        }
    }
}
