using DanmakuLite.Presentation;

namespace DanmakuLite.Desktop.Views.Feed;

// 虚拟化容器可以在动画结束前换绑到其他记录，旧帧不能改变新正文的可用宽度。
internal sealed class ReadInset(Control owner, Action<double> changed)
{
    private int _revision;

    internal double Left { get; private set; }

    internal void Update(ChatLine? line, bool animate)
    {
        int revision = ++_revision;
        double start = Left;
        double target = line is { CanMarkRead: true, IsMarkedRead: false } ? MessageMetrics.PendingInset : 0;
        if (start == target || !animate || !Motion.Enabled(owner))
        {
            Apply(target);
            return;
        }

        Motion.Run(owner, MessageMetrics.TransitionMilliseconds, progress =>
        {
            // 只在左边界跨越一个布局单位时重新断行。右边界和金额始终保持原位。
            Apply(Math.Round(start + (target - start) * progress));
        }, () => revision == _revision);
    }

    private void Apply(double value)
    {
        if (Left != value)
        {
            Left = value;
            changed(value);
        }
    }
}
