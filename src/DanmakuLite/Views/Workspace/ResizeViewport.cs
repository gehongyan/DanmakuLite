using System.Diagnostics;
using System.Windows.Threading;

namespace DanmakuLite.Views.Workspace;

// 系统连续拖动窗口边缘时，外框跟随鼠标，消息暂时沿用上一轮排版并贴住底边。
internal sealed class ResizeViewport : Decorator
{
    private readonly ResizePreviewTiming _timing = new();
    private readonly DispatcherTimer _layoutTimer = new(DispatcherPriority.Loaded);
    private Size? _heldSize;
    private long? _previewStarted;
    private long? _layoutFinished;

    internal bool IsResizing { get; private set; }
    internal event Action? ResizeStarted;
    internal event Action<Size>? ResizePreview;
    internal event Action<Size>? ResizeCompleted;

    public ResizeViewport()
    {
        ClipToBounds = true;
        _layoutTimer.Tick += Preview;
        Unloaded += (_, _) => CancelResize();
    }

    internal void BeginResize()
    {
        if (_heldSize != null || !IsVisible || ActualWidth <= 0 || ActualHeight <= 0)
        {
            return;
        }

        _heldSize = RenderSize;
        if (_previewStarted == null)
        {
            SchedulePreview();
        }
        if (!IsResizing)
        {
            IsResizing = true;
            ResizeStarted?.Invoke();
        }
    }

    private void SchedulePreview()
    {
        TimeSpan idle = _layoutFinished is long end ? Stopwatch.GetElapsedTime(end) : TimeSpan.Zero;
        _layoutTimer.Interval = _timing.DelayAfter(idle);
        _layoutTimer.Start();
    }

    private void Preview(object? sender, EventArgs e)
    {
        _layoutTimer.Stop();
        Size? previous = _heldSize;
        _heldSize = null;
        if (previous == null || previous == RenderSize)
        {
            return;
        }

        // 先监听布局完成，覆盖切栏时同步排列和 WPF 稍后才执行的测量、换行与排列。
        _previewStarted = Stopwatch.GetTimestamp();
        LayoutUpdated += OnPreviewLayoutUpdated;
        InvalidateMeasure();
        ResizePreview?.Invoke(RenderSize);
    }

    private void OnPreviewLayoutUpdated(object? sender, EventArgs e)
    {
        // 其他视口也可能触发布局通知，等本轮尺寸真正应用后再取样。
        if (_previewStarted is not long start || !IsMeasureValid || !IsArrangeValid)
        {
            return;
        }

        long end = Stopwatch.GetTimestamp();
        LayoutUpdated -= OnPreviewLayoutUpdated;
        _previewStarted = null;
        _layoutFinished = end;
        _timing.RecordLayout(Stopwatch.GetElapsedTime(start, end));
        if (_heldSize != null)
        {
            SchedulePreview();
        }
    }

    internal void FinishResize()
    {
        if (!IsResizing)
        {
            return;
        }

        // 松手时不等待下一次预览或尚未结束的计时。
        CancelResize();
        ResizeCompleted?.Invoke(RenderSize);
    }

    private void CancelResize()
    {
        IsResizing = false;
        _layoutTimer.Stop();
        if (_previewStarted != null)
        {
            LayoutUpdated -= OnPreviewLayoutUpdated;
            _previewStarted = null;
        }
        _layoutFinished = null;
        _timing.Reset();
        if (_heldSize != null)
        {
            _heldSize = null;
            InvalidateMeasure();
        }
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
