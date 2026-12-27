using System.Globalization;

namespace DanmakuLite.ViewModels.Messages;

internal sealed record EmoticonPack(long Id, string Title, string? Cover, LiveEmoticon[] Items)
{
    public string Initial => StringInfo.GetNextTextElement(Title);

    internal static EmoticonPack[] From(IEnumerable<LiveEmoticon> items) =>
        items.Where(item => item.IsPersonal).GroupBy(item => item.PackageId)
            .Select(group => new EmoticonPack(group.Key, group.First().Package,
                group.First().PackageCover ?? group.First().Url, group.ToArray())).ToArray();
}
