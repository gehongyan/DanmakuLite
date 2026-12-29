namespace DanmakuLite.Models.Layout;

// 单分类面板中两个手柄拖动的内容相同，只有分类名提供点击菜单。
internal readonly record struct PaneHandle(FeedGroup Groups, string? Category = null)
{
    internal string Label => Category ?? "⠿";
    internal string Name => $"拖动{Category ?? "整栏"}";

    internal string Tip
    {
        get
        {
            bool tool = EventGroup.IsTool(Groups);
            string drag = tool ? $"{Name}到边缘拆分，窗外浮动" : $"{Name}到中央合并，边缘拆分，窗外浮动";
            return Category == null ? drag : drag + (tool ? " · 点击管理面板" : " · 点击管理订阅");
        }
    }
}
