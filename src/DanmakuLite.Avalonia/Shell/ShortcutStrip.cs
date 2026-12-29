using DanmakuLite.Views.Toolbar;
using Path = Avalonia.Controls.Shapes.Path;

namespace DanmakuLite.Desktop.Shell;

// 右端的常显按钮从不移动。左侧被裁掉的部分不参与命中，仍可操作下方的房间信息。
internal sealed class ShortcutStrip : Canvas
{
    private readonly DispatcherTimer _close = new() { Interval = TimeSpan.FromMilliseconds(200) };
    private readonly Border _hint;
    private readonly Button _more;
    private Button[] _visible = [];
    private Button[] _hover = [];
    private bool _configured;
    private bool _menuOpen;
    private ShortcutLayout _layout;

    internal bool HasActions => _visible.Length + _hover.Length > 0;
    internal bool Expanded { get; private set; }
    internal double RestingWidth => _layout.RestingWidth;
    internal double ExpandedWidth => _layout.ExpandedWidth;
    internal event Action? ButtonsChanged;
    internal event Action? RevealChanged;

    internal ShortcutStrip(Button more)
    {
        _more = more;
        Path arrow = new()
        {
            Data = Geometry.Parse("M5,0 L1,4 L5,8"),
            StrokeThickness = 1.5,
            StrokeLineCap = PenLineCap.Round,
            StrokeJoin = PenLineJoin.Round,
            Opacity = 0.68,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        arrow.Bind(Path.StrokeProperty, arrow.GetResourceObservable("Muted"));
        _hint = new Border
        {
            Width = ShortcutLayout.HintWidth,
            Height = 30,
            Background = Brushes.Transparent,
            Child = arrow
        };
        Ui.Hint(_hint, "向左展开快捷操作");
        _close.Tick += (_, _) =>
        {
            _close.Stop();
            if (!IsPointerOver && !_menuOpen)
            {
                Collapse();
            }
        };
        PointerEntered += (_, _) => Expand();
        PointerExited += (_, _) => CloseAfterLeave();
        DetachedFromVisualTree += (_, _) => Collapse();
    }

    internal void Configure(Button[] visible, Button[] hover)
    {
        if (_configured && _visible.SequenceEqual(visible) && _hover.SequenceEqual(hover))
        {
            return;
        }
        Collapse();
        _configured = true;
        _visible = visible;
        _hover = hover;
        Children.Clear();
        Children.AddRange([_more, .. _hover, .. _visible, _hint]);
        _layout = default;
        // Canvas 的期望尺寸始终为零，按钮变化时要让标题栏重新分配可用宽度。
        ButtonsChanged?.Invoke();
    }

    internal void Fit(double width, double free)
    {
        double scale = TopLevel.GetTopLevel(this)?.RenderScaling ?? 1;
        double slot = Math.Round((width + 19 < 300 ? 26 : width + 19 < 360 ? 28 : 30) * scale) / scale;
        ShortcutLayout next = ShortcutLayout.Fit(_visible.Length, _hover.Length, slot, Math.Min(free, width), width);
        if (next == _layout)
        {
            return;
        }
        StopReveal();
        _layout = next;
        if (!_layout.CanExpand)
        {
            Expanded = false;
            _close.Stop();
        }
        Place();
    }

    private void Place()
    {
        Background = Expanded ? Brushes.Transparent : null;
        _hint.IsVisible = _layout.CanExpand && !Expanded;
        SetLeft(_hint, ExpandedWidth - RestingWidth);
        double right = ExpandedWidth;
        Add(_visible, _layout.VisibleCount, _layout.RestingCount);
        Add(_hover, _layout.HoverCount, 0);
        _more.IsVisible = _layout.HasMenu && Expanded;
        if (_layout.HasMenu)
        {
            _more.Width = _layout.SlotWidth;
            SetLeft(_more, 0);
        }

        void Add(Button[] group, int count, int resting)
        {
            for (int i = 0; i < group.Length; i++)
            {
                Button button = group[^(i + 1)];
                button.IsVisible = i < count && (Expanded || i < resting);
                if (i < count)
                {
                    right -= _layout.SlotWidth;
                    button.Width = _layout.SlotWidth;
                    SetLeft(button, right);
                }
            }
        }
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        if (finalSize != Bounds.Size)
        {
            StopReveal();
        }
        double top = (finalSize.Height - 30) / 2;
        foreach (Control child in Children)
        {
            if (child.IsVisible)
            {
                child.Arrange(new Rect(GetLeft(child), top, child.DesiredSize.Width, 30));
            }
        }
        return finalSize;
    }

    internal void MenuOpened(ContextMenu menu)
    {
        _menuOpen = true;
        menu.Closed += (_, _) =>
        {
            _menuOpen = false;
            CloseAfterLeave();
        };
    }

    private void CloseAfterLeave()
    {
        if (Expanded && !IsPointerOver && !_menuOpen)
        {
            _close.Start();
        }
    }

    private void Expand()
    {
        _close.Stop();
        if (Expanded || !_layout.CanExpand)
        {
            return;
        }
        Expanded = true;
        Place();
        double distance = Bounds.Width - RestingWidth;
        if (!Motion.Enabled(this) || distance <= 0 || Bounds.Height <= 0)
        {
            RevealChanged?.Invoke();
            return;
        }
        // 按钮裁剪与标题渐隐使用同一条移动边界，逐帧只更新一次位移。
        TranslateTransform movement = new(distance, 0);
        RectangleGeometry reveal = new(new Rect(Bounds.Size)) { Transform = movement };
        Clip = reveal;
        RevealChanged?.Invoke();
        Motion.Run(this, 120, progress =>
        {
            movement.X = distance * (1 - progress);
            if (progress >= 1)
            {
                Clip = null;
                RevealChanged?.Invoke();
            }
            else
            {
                // Avalonia 合成器缓存 Clip 的平台几何，变换同一对象时要显式同步。
                InvalidateVisual();
            }
        }, () => ReferenceEquals(Clip, reveal));
    }

    private void StopReveal()
    {
        if (Clip?.Transform is TranslateTransform movement)
        {
            movement.X = 0;
            Clip = null;
        }
    }

    internal bool Collapse()
    {
        _close.Stop();
        if (!Expanded)
        {
            return false;
        }
        StopReveal();
        Expanded = false;
        Place();
        RevealChanged?.Invoke();
        return true;
    }
}
