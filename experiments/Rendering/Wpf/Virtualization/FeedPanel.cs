using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using DanmakuLite.Presentation.Virtualization;

namespace RenderLab.WpfApp;

// 与 Avalonia 共用可变行高和滚动锚点。让 WPF 的生成器独立管理模板和容器回收。
internal sealed class FeedPanel : VirtualizingPanel, IScrollInfo
{
    private readonly FeedViewport<UIElement> _view = new();
    private readonly Func<int, double> _measure;
    private ItemCollection? _items;

    public FeedPanel()
    {
        _measure = MeasureRow;
        ClipToBounds = true;
    }

    public bool CanHorizontallyScroll { get; set; }
    public bool CanVerticallyScroll { get; set; }
    public double ExtentWidth => ViewportWidth;
    public double ExtentHeight => Math.Max(ViewportHeight, _view.Extent);
    public double ViewportWidth { get; private set; }
    public double ViewportHeight { get; private set; }
    public double HorizontalOffset => 0;
    public double VerticalOffset => _view.Offset;
    public ScrollViewer? ScrollOwner { get; set; }
    internal int Prepared { get; private set; }

    protected override Size MeasureOverride(Size availableSize)
    {
        if (_items == null)
        {
            // WPF 在首次访问子集合时关联容器生成器。
            _ = InternalChildren;
            _items = ItemsControl.GetItemsOwner(this).Items;
            _view.Reset(_items.Count);
            CollectionChangedEventManager.AddHandler(_items, CollectionChanged);
        }
        if (!double.IsFinite(availableSize.Width) || !double.IsFinite(availableSize.Height))
        {
            return default;
        }

        ViewportWidth = availableSize.Width;
        ViewportHeight = availableSize.Height;
        _view.Layout(ViewportWidth, ViewportHeight, _measure);
        RecycleOutsideViewport();
        ScrollOwner?.InvalidateScrollInfo();
        return availableSize;
    }

    private void CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.Action == NotifyCollectionChangedAction.Add && e.NewStartingIndex >= 0 && e.NewItems != null)
        {
            _view.Insert(e.NewStartingIndex, e.NewItems.Count);
        }
        else if (e.Action == NotifyCollectionChangedAction.Remove && e.OldStartingIndex >= 0 && e.OldItems != null)
        {
            _view.Remove(e.OldStartingIndex, e.OldItems.Count);
        }
        else
        {
            ItemContainerGenerator.RemoveAll();
            RemoveInternalChildRange(0, InternalChildren.Count);
            _view.Reset(_items?.Count ?? 0);
        }
        InvalidateMeasure();
    }

    protected override void OnItemsChanged(object sender, ItemsChangedEventArgs args)
    {
        base.OnItemsChanged(sender, args);
        if (args.Action == NotifyCollectionChangedAction.Remove && args.ItemUICount > 0)
        {
            RemoveInternalChildRange(args.Position.Index, args.ItemUICount);
        }
    }

    private double MeasureRow(int index)
    {
        FeedRow<UIElement> row = _view[index];
        UIElement child = row.Container ??= Realize(index);
        child.Measure(new Size(ViewportWidth, double.PositiveInfinity));
        return child.DesiredSize.Height;
    }

    private UIElement Realize(int index)
    {
        IItemContainerGenerator generator = ItemContainerGenerator;
        GeneratorPosition position = generator.GeneratorPositionFromIndex(index);
        int insertAt = position.Offset == 0 ? position.Index : position.Index + 1;
        using IDisposable scope = generator.StartAt(position, GeneratorDirection.Forward, true);
        if (generator.GenerateNext(out bool created) is not UIElement child)
        {
            throw new InvalidOperationException("WPF 未能生成消息容器。");
        }
        // 回收池返回的旧对象也需要重新加入可视树并绑定。
        if (created || VisualTreeHelper.GetParent(child) != this)
        {
            InsertInternalChild(insertAt, child);
            generator.PrepareItemContainer(child);
            Prepared++;
        }
        return child;
    }

    private void RecycleOutsideViewport()
    {
        IRecyclingItemContainerGenerator generator = (IRecyclingItemContainerGenerator)ItemContainerGenerator;
        for (int i = InternalChildren.Count - 1; i >= 0; i--)
        {
            GeneratorPosition position = new(i, 0);
            int index = generator.IndexFromGeneratorPosition(position);
            if (index < _view.First || index >= _view.End)
            {
                _view[index].Container = null;
                generator.Recycle(position, 1);
                RemoveInternalChildRange(i, 1);
            }
        }
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        double y = _view.Top;
        for (int i = _view.First; i < _view.End; i++)
        {
            FeedRow<UIElement> row = _view[i];
            row.Container?.Arrange(new Rect(0, y, finalSize.Width, row.Height));
            y += row.Height;
        }
        return finalSize;
    }

    public void SetVerticalOffset(double offset)
    {
        if (double.IsPositiveInfinity(offset))
        {
            _view.Follow();
        }
        else
        {
            _view.ScrollTo(offset, ViewportHeight);
        }
        InvalidateMeasure();
    }

    public Rect MakeVisible(Visual visual, Rect rectangle)
    {
        if (rectangle.IsEmpty || !IsAncestorOf(visual))
        {
            return Rect.Empty;
        }
        Rect bounds = visual.TransformToAncestor(this).TransformBounds(rectangle);
        double delta = bounds.Top < 0 ? bounds.Top : Math.Max(0, bounds.Bottom - ViewportHeight);
        if (delta != 0)
        {
            SetVerticalOffset(VerticalOffset + delta);
            bounds.Offset(0, -delta);
        }
        return Rect.Intersect(bounds, new Rect(0, 0, ViewportWidth, ViewportHeight));
    }

    public void LineUp() => SetVerticalOffset(VerticalOffset - 16);
    public void LineDown() => SetVerticalOffset(VerticalOffset + 16);
    public void MouseWheelUp() => SetVerticalOffset(VerticalOffset - 48);
    public void MouseWheelDown() => SetVerticalOffset(VerticalOffset + 48);
    public void PageUp() => SetVerticalOffset(VerticalOffset - ViewportHeight);
    public void PageDown() => SetVerticalOffset(VerticalOffset + ViewportHeight);

    // 消息按视口宽度换行，列表不支持横向滚动。
    public void SetHorizontalOffset(double offset) { }
    public void LineLeft() { }
    public void LineRight() { }
    public void MouseWheelLeft() { }
    public void MouseWheelRight() { }
    public void PageLeft() { }
    public void PageRight() { }
}
