using System.Windows.Shapes;
using System.Windows.Threading;
using DanmakuLite.Effects;

namespace DanmakuLite.Views.Toolbar;

// 常显与悬停按钮共用一组控件。收起时左侧区域可直接操作下方的房间信息。
internal abstract class ShortcutPanel : Panel
{
    private readonly List<Button> _visible = [];
    private readonly List<Button> _hover = [];
    private readonly Border _hint = new() { Background = Brushes.Transparent };
    private readonly DispatcherTimer _close = new() { Interval = TimeSpan.FromMilliseconds(200) };
    private double _freeWidth = double.PositiveInfinity;
    private double _buttonWidth = 30;
    private bool _configurationChanged;
    private ShortcutLayout _layout;

    protected abstract Button More { get; }
    protected abstract bool MenuOpen { get; }
    internal bool HasActions => _visible.Count + _hover.Count > 0;
    internal double RestingWidth => _layout.RestingWidth;
    internal bool IsExpanded { get; private set; }
    internal event Action? ExpansionChanged;

    protected ShortcutPanel()
    {
        Path arrow = new()
        {
            Data = Geometry.Parse("M5,0 L1,4 L5,8"),
            StrokeThickness = 1.5,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round,
            Opacity = 0.68,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        arrow.SetResourceReference(Shape.StrokeProperty, "Muted");
        _hint.Child = arrow;
        _close.Tick += (_, _) =>
        {
            _close.Stop();
            if (!IsMouseOver && !MenuOpen)
            {
                Collapse();
            }
        };
        IsVisibleChanged += (_, _) =>
        {
            if (!IsVisible)
            {
                Collapse();
            }
        };
    }

    protected void SetButtonOrder(IEnumerable<Button> buttons)
    {
        Children.Clear();
        Children.Add(_hint);
        Children.Add(More);
        foreach (Button button in buttons)
        {
            Children.Add(button);
        }
    }

    protected void BeginConfiguration(double width)
    {
        _buttonWidth = width;
        _visible.Clear();
        _hover.Clear();
        More.Width = width;
        _configurationChanged = true;
        InvalidateMeasure();
    }

    protected void AddAction(Button button, bool hover)
    {
        button.Width = _buttonWidth;
        (hover ? _hover : _visible).Add(button);
    }

    internal void MeasureForHeader(Size available, double freeWidth)
    {
        if (!_freeWidth.Equals(freeWidth))
        {
            _freeWidth = freeWidth;
            InvalidateMeasure();
        }
        Measure(available);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        double scale = UseLayoutRounding ? VisualTreeHelper.GetDpi(this).DpiScaleX : 1;
        double slot = Math.Round(_buttonWidth * scale) / scale;
        ShortcutLayout layout = ShortcutLayout.Fit(_visible.Count, _hover.Count, slot,
            Math.Min(_freeWidth, availableSize.Width), availableSize.Width);
        if (_configurationChanged || _layout != layout)
        {
            Clip = null;
            _layout = layout;
            _configurationChanged = false;
            if (!_layout.CanExpand)
            {
                _close.Stop();
                IsExpanded = false;
            }
            ApplyVisibility();
        }

        Size buttonSize = new(slot, availableSize.Height);
        foreach (UIElement child in InternalChildren)
        {
            child.Measure(buttonSize);
        }
        return new Size(_layout.ExpandedWidth, HasActions ? 30 : 0);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        if (finalSize != RenderSize)
        {
            Clip = null;
        }
        double top = (finalSize.Height - 30) / 2;
        double right = finalSize.Width;
        ArrangeFromRight(_visible, _layout.VisibleCount, top, ref right);
        ArrangeFromRight(_hover, _layout.HoverCount, top, ref right);
        if (_layout.HasMenu)
        {
            More.Arrange(new Rect(right - _layout.SlotWidth, top, _layout.SlotWidth, 30));
        }
        if (_layout.CanExpand)
        {
            _hint.Arrange(new Rect(finalSize.Width - RestingWidth, top, ShortcutLayout.HintWidth, 30));
        }
        return finalSize;
    }

    private void ArrangeFromRight(List<Button> buttons, int count, double top, ref double right)
    {
        for (int index = buttons.Count - 1; index >= buttons.Count - count; index--)
        {
            right -= _layout.SlotWidth;
            buttons[index].Arrange(new Rect(right, top, _layout.SlotWidth, 30));
        }
    }

    private void ApplyVisibility()
    {
        Visibility floating = IsExpanded ? Visibility.Visible : Visibility.Hidden;
        // 只接住按钮间隙的鼠标事件，保持窗口原本的颜色和透明度。
        Background = IsExpanded ? Brushes.Transparent : null;
        _hint.Visibility = _layout.CanExpand && !IsExpanded ? Visibility.Visible : Visibility.Hidden;
        More.Visibility = _layout.HasMenu ? floating : Visibility.Collapsed;
        SetVisibility(_visible, _layout.VisibleCount, _layout.RestingCount, floating);
        SetVisibility(_hover, _layout.HoverCount, 0, floating);
    }

    private static void SetVisibility(List<Button> buttons, int count, int resting, Visibility floating)
    {
        for (int i = 0; i < buttons.Count; ++i)
        {
            int fromRight = buttons.Count - i;
            buttons[i].Visibility = fromRight > count ? Visibility.Collapsed
                : fromRight <= resting ? Visibility.Visible : floating;
        }
    }

    protected override void OnMouseEnter(MouseEventArgs e)
    {
        base.OnMouseEnter(e);
        _close.Stop();
        if (IsExpanded || !_layout.CanExpand)
        {
            return;
        }

        IsExpanded = true;
        ApplyVisibility();
        Motion.RevealFromRight(this, RestingWidth);
        ExpansionChanged?.Invoke();
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        CloseAfterLeave();
    }

    protected void CloseAfterLeave()
    {
        if (IsExpanded && !IsMouseOver && !MenuOpen)
        {
            _close.Start();
        }
    }

    internal bool Collapse()
    {
        _close.Stop();
        if (!IsExpanded)
        {
            return false;
        }
        IsExpanded = false;
        Clip = null;
        ApplyVisibility();
        ExpansionChanged?.Invoke();
        return true;
    }
}
