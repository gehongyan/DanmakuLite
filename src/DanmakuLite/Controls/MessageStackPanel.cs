using DanmakuLite.ViewModels;

namespace DanmakuLite.Controls;

// 首次打开已有历史的标签时，先取得一条记录的高度，再从末尾生成实际视口。
// 让 WPF 继续负责可变行高、像素滚动、回收和用户向前翻阅。
internal sealed class MessageStackPanel : VirtualizingStackPanel
{
    private bool _initialized;
    private bool _followEnd;
    private MessageScrollAnimation? _motion;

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
        // WPF 会分次测量换行与卡片。只在本次跟随的排版完成前，对有偏差的测量再校正一次。
        if (_followEnd && ExtentHeight > ViewportHeight
            && Math.Abs(ExtentHeight - ViewportHeight - VerticalOffset) >= 1)
        {
            SetVerticalOffset(double.PositiveInfinity);
            size = base.MeasureOverride(constraint);
        }
        return size;
    }
}
