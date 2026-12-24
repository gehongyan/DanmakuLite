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
        var names = session.EmoticonPackageNames;
        var packs = items.Where(item => item.IsPersonal).ToLookup(item => item.PackageId);
        if (packs.Count == 0) return;
        var missing = packs.Select(group => group.Key).Where(id => !names.ContainsKey(id));
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(4));
        try
        {
            foreach (var ids in missing.Chunk(50))
            {
                var url = "https://api.bilibili.com/x/emote/package?business=reply&ids=" + string.Join(",", ids);
                var reply = await transport.RequestAsync(session, url, timeout.Token, referer).ConfigureAwait(false);
                var packages = Field(Field(reply, "data"), "packages");
                if (packages.ValueKind != JsonValueKind.Array) continue;
                foreach (var package in packages.EnumerateArray())
                {
                    if (Number(package, "id") is not long id || !ids.Contains(id)) continue;
                    string title = Text(package, "text").Trim();
                    if (title.Length is > 0 and <= 128 && !title.Any(char.IsControl)) names.TryAdd(id, title);
                }
            }
        }
        catch (Exception error) when (error is BilibiliException or HttpRequestException or IOException or OperationCanceledException)
        {
            // 名称查询失败时仍可通过封面和包号选择表情。
            ct.ThrowIfCancellationRequested();
        }
        foreach (var group in packs)
            if (names.TryGetValue(group.Key, out var name))
                foreach (var item in group) item.Package = name;
    }
}
