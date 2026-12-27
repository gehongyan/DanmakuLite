namespace DanmakuLite.ViewModels.Messages;

internal sealed record EmoticonRow(string? Title, LiveEmoticon[] Items)
{
    // 每行一个虚拟化容器，面板滚动时才为相邻行加载缩略图。
    internal static IEnumerable<EmoticonRow> From(IEnumerable<LiveEmoticon> items, bool showTitles = true)
    {
        foreach (IGrouping<(long PackageId, string Package), LiveEmoticon> package in items.GroupBy(item =>
            (item.PackageId, item.Package)))
        {
            string? title = showTitles ? package.Key.Package : null;
            foreach (LiveEmoticon[] row in package.Chunk(4))
            {
                yield return new EmoticonRow(title, row);
                title = null;
            }
        }
    }
}
