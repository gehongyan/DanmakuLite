using System.Windows.Threading;

namespace DanmakuLite.Views.Workspace;

// 系统连续拖动窗口边缘时，外框跟随鼠标，消息暂时沿用上一轮排版并贴住底边。
internal sealed class ResizeViewport : Decorator
{
    private readonly DispatcherTimer _layoutTimer = new(DispatcherPriority.Background)
    {
        Interval = TimeSpan.FromMilliseconds(80)
    };
    private Size? _heldSize;

    public ResizeViewport()
    {
        ClipToBounds = true;
        _layoutTimer.Tick += (_, _) => FinishResize();
        Unloaded += (_, _) => FinishResize();
    }

    internal void BeginResize()
    {
        if (_heldSize != null || !IsVisible || ActualWidth <= 0 || ActualHeight <= 0)
        {
            return;
        }

        // 从本轮第一次变更起计时，长时间拖动也能看到中间的布局。
        _heldSize = RenderSize;
        _layoutTimer.Start();
    }

    internal void FinishResize()
    {
        if (_heldSize == null)
        {
            return;
        }

        _layoutTimer.Stop();
        _heldSize = null;
        InvalidateMeasure();
    }

    protected override Size MeasureOverride(Size available)
    {
        if (_heldSize is not { } size)
        {
            return base.MeasureOverride(available);
        }

        Child?.Measure(size);
        return new Size(Math.Min(available.Width, size.Width), Math.Min(available.Height, size.Height));
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        if (_heldSize is not { } size)
        {
            return base.ArrangeOverride(finalSize);
        }

        Child?.Arrange(new Rect(0, finalSize.Height - size.Height, size.Width, size.Height));
        return finalSize;
    }
}
