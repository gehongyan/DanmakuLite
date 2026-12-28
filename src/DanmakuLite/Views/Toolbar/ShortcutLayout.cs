namespace DanmakuLite.Views.Toolbar;

// 从右端保留常显按钮，展开时只往左补齐，最后才为放不下的操作留出菜单入口。
internal readonly record struct ShortcutLayout(
    double SlotWidth,
    int RestingCount,
    int VisibleCount,
    int HoverCount,
    bool HasMenu)
{
    internal const double HintWidth = 16;

    internal int SlotCount => VisibleCount + HoverCount + (HasMenu ? 1 : 0);
    internal bool CanExpand => RestingCount < SlotCount;
    internal double RestingWidth => RestingCount * SlotWidth + (CanExpand ? HintWidth : 0);
    internal double ExpandedWidth => SlotCount * SlotWidth;

    internal static ShortcutLayout Fit(int visible, int hover, double slotWidth, double freeWidth, double fullWidth)
    {
        int capacity = Slots(fullWidth, slotWidth, visible + hover);
        bool menu = visible + hover > capacity && capacity > 0;
        int buttons = menu ? capacity - 1 : capacity;
        int shown = Math.Min(visible, buttons);
        int resting = !menu && hover == 0 && Slots(freeWidth, slotWidth, shown) == shown
            ? shown
            : Slots(freeWidth - HintWidth, slotWidth, shown);
        return new ShortcutLayout(slotWidth, resting, shown, buttons - shown, menu);
    }

    // 分数 DPI 下多个按钮宽度相加可能比可用宽度多出浮点尾差。
    private static int Slots(double width, double slot, int limit) =>
        (int)Math.Clamp(Math.Floor(width / slot + 1e-8), 0, limit);
}
