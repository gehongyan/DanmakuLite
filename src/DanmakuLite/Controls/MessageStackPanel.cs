using DanmakuLite.Effects;
using DanmakuLite.ViewModels;

using DanmakuLite.Services.Diagnostics;

namespace DanmakuLite.Controls;

// 首次打开已有历史的标签时，先取得一条记录的高度，再从末尾生成实际视口。
// 让 WPF 继续负责可变行高、像素滚动、回收和用户向前翻阅。
internal sealed class MessageStackPanel : VirtualizingStackPanel
{
    private bool _initialized;
    private bool _followEnd;
    private MessageScrollAnimation? _motion;
    internal bool IsWheelScrolling => _motion?.IsWheelScrolling == true;

    public MessageStackPanel()
    {
        IsVisibleChanged += (_, e) =>
        {
            if (e.NewValue is false)
            {
                StopScrolling();
            }
        };
    }

    internal void FollowTail(ListBox list, ChatLine? previous)
    {
        if (previous != null)
        {
            _motion ??= new MessageScrollAnimation(this);
            _motion.Prepare(list, previous);
        }
        _followEnd = true;
        SetVerticalOffset(double.PositiveInfinity);
    }

    internal void StopScrolling()
    {
        _followEnd = false;
        _motion?.Cancel();
    }

    public override void MouseWheelUp()
    {
        PrepareWheel(VerticalOffset > 0);
        base.MouseWheelUp();
    }

    public override void MouseWheelDown()
    {
        PrepareWheel(VerticalOffset < ExtentHeight - ViewportHeight);
        base.MouseWheelDown();
    }

    private void PrepareWheel(bool canMove)
    {
        // 让 WPF 处理系统设置的滚动行数、整页滚动和边界。此处只记录排版前的位置。
        _followEnd = false;
        if (canMove && IsVisible && Motion.IsEnabledFor(this))
        {
            _motion ??= new MessageScrollAnimation(this);
            _motion.PrepareWheel();
        }
    }

    protected override void OnCleanUpVirtualizedItem(CleanUpVirtualizedItemEventArgs e)
    {
        base.OnCleanUpVirtualizedItem(e);
        if (_motion?.ShouldRetain(e.UIElement) == true)
        {
            e.Cancel = true;
        }
    }

    protected override Size ArrangeOverride(Size arrangeSize)
    {
        if (arrangeSize != RenderSize)
        {
            StopScrolling();
        }

        Size size = base.ArrangeOverride(arrangeSize);
        _followEnd = false;
        _motion?.AfterLayout();
        return size;
    }

    protected override Size MeasureOverride(Size constraint)
    {
        using DurationScope measurement = PerformanceMeter.Layout();
        if (!_initialized && ScrollOwner != null && IsVisible && constraint.Height > 1)
        {
            _initialized = true;
            if (double.IsFinite(constraint.Height)
                && ItemsControl.GetItemsOwner(this) is MessageListBox { Items.Count: > 1, FollowEnd: true })
            {
                // 列表第一次测量前没有可滚动范围，此时直接设置偏移量会被忽略。
                base.MeasureOverride(new Size(constraint.Width, 1));
                _followEnd = true;
                SetVerticalOffset(double.PositiveInfinity);
            }
        }

        Size size = base.MeasureOverride(constraint);
        // 换行与卡片在首次排列后仍可能变矮。只修正跟随中的越界，保留用户主动回看的位置。
        double remaining = ExtentHeight - ViewportHeight - VerticalOffset;
        if (ExtentHeight > ViewportHeight && Math.Abs(remaining) >= 1
            && (_followEnd || remaining < 0 && ItemsControl.GetItemsOwner(this) is MessageListBox { FollowEnd: true }))
        {
            SetVerticalOffset(double.PositiveInfinity);
            size = base.MeasureOverride(constraint);
        }
        return size;
    }
}
