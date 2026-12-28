using System.Windows.Threading;

namespace DanmakuLite.Views.Workspace;

// 系统连续拖动窗口边缘时，外框跟随鼠标，消息暂时沿用上一轮排版并贴住底边。
internal sealed class ResizeViewport : Decorator
{
    private readonly DispatcherTimer _layoutTimer = new(DispatcherPriority.Loaded)
    {
        Interval = TimeSpan.FromMilliseconds(80)
    };
    private Size? _heldSize;

    internal bool IsResizing { get; private set; }
    internal event Action? ResizeStarted;
    internal event Action<Size>? ResizePreview;
    internal event Action<Size>? ResizeCompleted;

    public ResizeViewport()
    {
        ClipToBounds = true;
        _layoutTimer.Tick += (_, _) =>
        {
            // 外框已完成本轮排列。先选好栏数，再让子控件按最新尺寸统一测量。
            ReleasePreview();
            ResizePreview?.Invoke(RenderSize);
        };
        Unloaded += (_, _) =>
        {
            // 关闭窗口时只取消预览，避免在卸载过程中重新创建分栏和浮窗。
            IsResizing = false;
            ReleasePreview();
        };
    }

    internal void BeginResize()
    {
        if (_heldSize != null || !IsVisible || ActualWidth <= 0 || ActualHeight <= 0)
        {
            return;
        }

        if (!IsResizing)
        {
            IsResizing = true;
            ResizeStarted?.Invoke();
        }

        // 从本轮第一次变更起计时，不因后续的拖动消息延后预览。
        _heldSize = RenderSize;
        _layoutTimer.Start();
    }

    internal void FinishResize()
    {
        if (!IsResizing)
        {
            return;
        }

        // 松手时即使离上次预览不足一轮，也要按精确尺寸完成布局。
        IsResizing = false;
        ReleasePreview();
        ResizeCompleted?.Invoke(RenderSize);
    }

    private void ReleasePreview()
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
