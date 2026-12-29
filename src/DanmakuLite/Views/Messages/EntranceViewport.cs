namespace DanmakuLite.Views.Messages;

// 先为输入框分配空间。极小窗口里，进场提示最多占到还剩一行弹幕，超出时允许上下滚动。
internal sealed class EntranceViewport : ScrollViewer
{
    protected override Size MeasureOverride(Size constraint)
    {
        const double feedHeight = 36;
        return base.MeasureOverride(new Size(constraint.Width, Math.Max(0, constraint.Height - feedHeight)));
    }
}
