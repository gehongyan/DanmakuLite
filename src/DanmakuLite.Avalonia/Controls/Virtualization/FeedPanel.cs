using System.Collections.Specialized;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Generators;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.VisualTree;
using DanmakuLite.Presentation.Virtualization;

using DanmakuLite.Services.Diagnostics;

namespace DanmakuLite.Desktop.Controls.Virtualization;

/// <summary>按实际可见范围复用 ListBoxItem。追加时保留仍处于视口中的容器及其文字布局。</summary>
internal sealed class FeedPanel : VirtualizingPanel, ILogicalScrollable
{
    internal const int SpareLimit = 24;
    private readonly FeedViewport<Control> _view = new();
    private readonly Dictionary<Control, FeedRow<Control>> _active = [];
    private readonly Dictionary<object, Stack<Control>> _pool = [];
    private readonly Func<int, double> _measure;
    private int _spares;
    private Size _lastExtent;
    private double _lastOffset;
    private bool _publishing;
    private FeedScroll? _motion;

    static FeedPanel()
    {
        ClipToBoundsProperty.OverrideDefaultValue<FeedPanel>(true);
    }

    internal FeedPanel()
    {
        _measure = MeasureRow;
    }

    public event EventHandler? ScrollInvalidated;
    public bool CanHorizontallyScroll { get; set; }
    public bool CanVerticallyScroll { get; set; }
    public bool IsLogicalScrollEnabled => true;
    public Size Viewport { get; private set; }
    public Size Extent => new(Viewport.Width, Math.Max(Viewport.Height, _view.Extent));
    public Size ScrollSize => new(0, WheelDistance(Motion.WheelLines, Viewport.Height));
    public Size PageScrollSize => Viewport;

    // WPF 的像素滚动每行移动 16 DIP。Windows 的 WHEEL_PAGESCROLL 按有符号整数读取时为 -1。
    internal static double WheelDistance(int lines, double viewportHeight) => lines > 0 ? lines * 16d : viewportHeight;

    public Vector Offset
    {
        get => new(0, _view.Offset);
        set
        {
            if (!_publishing && value.Y != _view.Offset && !double.IsNaN(value.Y))
            {
                if (_motion is { Pending: false })
                {
                    StopScrolling();
                }
                _view.ScrollTo(value.Y, Viewport.Height);
                InvalidateMeasure();
            }
        }
    }

    private ItemContainerGenerator Generator => ItemContainerGenerator
        ?? throw new InvalidOperationException("消息面板尚未关联列表。");

    internal bool IsWheelScrolling => _motion?.IsWheelScrolling == true;

    internal bool IsVisibleItem(object item)
    {
        double offset = _motion?.Offset ?? 0;
        foreach (Control control in _active.Keys)
        {
            if (ReferenceEquals(control.DataContext, item))
            {
                return control.Bounds.Top + offset < Viewport.Height && control.Bounds.Bottom + offset > 0;
            }
        }
        return false;
    }

    internal void PrepareWheel(double delta)
    {
        if (delta == 0 || !IsEffectivelyVisible || !Motion.Enabled(this)
            || (delta > 0 ? Offset.Y <= 0 : Offset.Y + Viewport.Height >= Extent.Height))
        {
            return;
        }
        _motion ??= new FeedScroll(this, _view);
        _motion.PrepareWheel();
        InvalidateMeasure();
    }

    internal void StopScrolling() => _motion?.Stop();

    internal void PrepareAppend(object previous, int intervalMs)
    {
        if (!IsEffectivelyVisible || !Motion.Enabled(this) || _lastExtent.Height <= Viewport.Height
            || _lastExtent.Height - _lastOffset - Viewport.Height >= 1 || Items.Count < 2
            || ReferenceEquals(Items[^1], previous))
        {
            StopScrolling();
            return;
        }

        // 多批消息可能合并到一次布局，保留最早一次捕获的画面位置。
        if (_motion is { Pending: true, IsWheelScrolling: false })
        {
            return;
        }
        foreach ((Control control, FeedRow<Control> row) in _active)
        {
            if (ReferenceEquals(control.DataContext, previous))
            {
                _motion ??= new FeedScroll(this, _view);
                _motion.PrepareAppend(row, intervalMs);
                return;
            }
        }
        StopScrolling();
    }

    internal void Follow()
    {
        _view.Follow();
        InvalidateMeasure();
    }

    protected override void OnItemsControlChanged(ItemsControl? oldValue)
    {
        StopScrolling();
        _active.Clear();
        _pool.Clear();
        _spares = 0;
        _view.Reset(Items.Count);
    }

    protected override void OnItemsChanged(IReadOnlyList<object?> items, NotifyCollectionChangedEventArgs e)
    {
        if (e.Action == NotifyCollectionChangedAction.Add && e.NewStartingIndex >= 0 && e.NewItems != null)
        {
            _view.Insert(e.NewStartingIndex, e.NewItems.Count);
            ShiftIndices(e.NewStartingIndex, e.NewItems.Count);
        }
        else if (e.Action == NotifyCollectionChangedAction.Remove && e.OldStartingIndex >= 0 && e.OldItems != null)
        {
            int start = e.OldStartingIndex;
            int count = e.OldItems.Count;
            for (int i = start; i < start + count; i++)
            {
                Recycle(_view[i]);
            }
            _view.Remove(start, count);
            ShiftIndices(start + count, -count);
        }
        else
        {
            StopScrolling();
            foreach (FeedRow<Control> row in _active.Values)
            {
                Recycle(row);
            }
            _view.Reset(items.Count);
        }
        InvalidateMeasure();
    }

    private void ShiftIndices(int start, int delta)
    {
        foreach (FeedRow<Control> row in _active.Values)
        {
            if (row.Index >= start && row.Container is { } control)
            {
                int old = row.Index;
                row.Index += delta;
                Generator.ItemContainerIndexChanged(control, old, row.Index);
            }
        }
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        using DurationScope measurement = PerformanceMeter.Layout();
        // 模板首次测量可能还没有切换到逻辑滚动。让 ScrollViewer 取得有限视口后重新测量。
        if (!double.IsFinite(availableSize.Width) || !double.IsFinite(availableSize.Height))
        {
            RaiseScrollInvalidated(EventArgs.Empty);
            return Viewport;
        }
        Size previous = Viewport;
        Viewport = availableSize;
        if (previous != Viewport || _motion is { Active: true } && !Motion.Enabled(this))
        {
            StopScrolling();
        }
        _view.Layout(availableSize.Width, availableSize.Height, _measure);
        _motion?.Measure();
        foreach (FeedRow<Control> row in _active.Values)
        {
            if ((row.Index < _view.First || row.Index >= _view.End) && _motion?.Retains(row.Index) != true)
            {
                Recycle(row);
            }
        }

        if (previous != Viewport || _lastOffset != _view.Offset || _lastExtent != Extent)
        {
            _lastExtent = Extent;
            _lastOffset = _view.Offset;
            RaiseScrollInvalidated(EventArgs.Empty);
        }
        return availableSize;
    }

    private double MeasureRow(int index)
    {
        FeedRow<Control> row = _view[index];
        Control control = row.Container ?? Realize(row, index);
        control.Measure(new Size(Viewport.Width, double.PositiveInfinity));
        return control.DesiredSize.Height;
    }

    private Control Realize(FeedRow<Control> row, int index)
    {
        object? item = Items[index];
        ItemContainerGenerator generator = Generator;
        if (!generator.NeedsContainer(item, index, out object? key))
        {
            throw new InvalidOperationException("消息面板只接收消息数据。");
        }

        Control? cached = TakeSpare(key);
        Control control = cached ?? generator.CreateContainer(item, index, key);
        row.Container = control;
        row.RecycleKey = key;
        row.Index = index;
        _active.Add(control, row);
        generator.PrepareItemContainer(control, item, index);
        if (cached == null)
        {
            AddInternalChild(control);
        }
        else
        {
            control.ClearValue(IsVisibleProperty);
        }
        generator.ItemContainerPrepared(control, item, index);
        return control;
    }

    private Control? TakeSpare(object? key)
    {
        if (key == null || !_pool.TryGetValue(key, out Stack<Control>? stack) || !stack.TryPop(out Control? cached))
        {
            return null;
        }
        _spares--;
        return cached;
    }

    private void Recycle(FeedRow<Control> row)
    {
        if (row.Container is not { } control)
        {
            return;
        }
        row.Container = null;
        row.Index = -1;
        _active.Remove(control);
        object? key = row.RecycleKey;
        row.RecycleKey = null;
        bool reuse = _spares < SpareLimit && control is IRecyclableRow { CanRecycle: true };
        Generator.ClearItemContainer(control);
        if (key == null || !reuse)
        {
            RemoveInternalChild(control);
            return;
        }

        // 保留少量已套用模板的行，不把旧消息和图片留在池中。隐藏行不参与测量、导航或命中测试。
        control.IsVisible = false;
        control.DataContext = null;
        if (!_pool.TryGetValue(key, out Stack<Control>? stack))
        {
            _pool[key] = stack = new Stack<Control>();
        }
        stack.Push(control);
        _spares++;
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        double y = _view.Top;
        for (int i = _view.First; i < _view.End; i++)
        {
            FeedRow<Control> row = _view[i];
            row.Container?.Arrange(new Rect(0, y, finalSize.Width, row.Height));
            y += row.Height;
        }
        _motion?.Arrange(finalSize.Width);
        return finalSize;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        StopScrolling();
        base.OnDetachedFromVisualTree(e);
    }

    protected override Control? ContainerFromIndex(int index) =>
        (uint)index < (uint)_view.Count ? _view[index].Container : null;

    protected override int IndexFromContainer(Control container) =>
        _active.TryGetValue(container, out FeedRow<Control>? row) ? row.Index : -1;

    protected override IEnumerable<Control> GetRealizedContainers() => _active.Keys;

    public void RaiseScrollInvalidated(EventArgs e)
    {
        // ScrollViewer 先更新可滚动范围，再同步偏移量。忽略这期间的中间值。
        _publishing = true;
        try
        {
            ScrollInvalidated?.Invoke(this, e);
        }
        finally
        {
            _publishing = false;
        }
    }

    public bool BringIntoView(Control target, Rect targetRect)
    {
        if (target.TranslatePoint(targetRect.TopLeft, this) is not { } point)
        {
            return false;
        }
        double delta = point.Y < 0 ? point.Y : Math.Max(0, point.Y + targetRect.Height - Viewport.Height);
        if (delta == 0)
        {
            return false;
        }
        Offset += new Vector(0, delta);
        return true;
    }

    protected override Control? ScrollIntoView(int index)
    {
        StopScrolling();
        if ((uint)index >= (uint)_view.Count)
        {
            return null;
        }
        if (ContainerFromIndex(index) is { } control)
        {
            BringIntoView(control, new Rect(control.Bounds.Size));
            return control;
        }
        _view.JumpTo(index);
        InvalidateMeasure();
        UpdateLayout();
        return ContainerFromIndex(index);
    }

    public Control? GetControlInDirection(NavigationDirection direction, Control? from) =>
        GetControl(direction, from, false) as Control;

    protected override IInputElement? GetControl(NavigationDirection direction, IInputElement? from, bool wrap)
    {
        int current = from is Control control ? IndexFromContainer(control) : -1;
        int index = direction switch
        {
            NavigationDirection.First => 0,
            NavigationDirection.Last => _view.Count - 1,
            NavigationDirection.Next or NavigationDirection.Down => current + 1,
            NavigationDirection.Previous or NavigationDirection.Up => current - 1,
            _ => current
        };
        if (wrap && _view.Count != 0)
        {
            index = (index + _view.Count) % _view.Count;
        }
        return index == current ? null : ScrollIntoView(index);
    }
}
