namespace DanmakuLite.Controls;

// 首次打开已有历史的标签时，先取得一条记录的高度，再从末尾生成实际视口。
// 让 WPF 继续负责可变行高、像素滚动、回收和用户向前翻阅。
internal sealed class MessageStackPanel : VirtualizingStackPanel
{
    private bool _initialized;

    protected override Size MeasureOverride(Size constraint)
    {
        if (!_initialized && ScrollOwner != null && IsVisible && constraint.Height > 1)
        {
            _initialized = true;
            if (double.IsFinite(constraint.Height)
                && ItemsControl.GetItemsOwner(this) is MessageListBox { Items.Count: > 1, FollowEnd: true })
            {
                // 列表第一次测量前没有可滚动范围，此时直接设置偏移量会被忽略。
                base.MeasureOverride(new Size(constraint.Width, 1));
                SetVerticalOffset(double.PositiveInfinity);
            }
        }

        return base.MeasureOverride(constraint);
    }
}
