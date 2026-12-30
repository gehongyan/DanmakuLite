using DanmakuLite.Presentation;

namespace DanmakuLite.Desktop.Views.Feed;

// 浮在正文上方。退场第一帧就让出鼠标，保留原生按钮的键盘和辅助功能。
internal sealed class RowActions : Decorator
{
    private static readonly StyledProperty<IBrush?> SurfaceProperty = Border.BackgroundProperty.AddOwner<RowActions>();
    private static readonly StyledProperty<IBrush?> OutlineProperty = Border.BorderBrushProperty.AddOwner<RowActions>();

    private static readonly Geometry PinShape = Geometry.Parse(
        "M10.4,1.5 L14.5,5.6 L13.3,6.8 L12.5,6.7 L10,9.2 Q10.6,11.3 9.1,13.1 " +
        "L2.9,6.9 Q4.7,5.4 6.8,6 L9.3,3.5 L9.2,2.7 Z M6,10 L1.8,14.2");

    private readonly TranslateTransform _slide = new(MessageMetrics.ActionSlide, 0);
    private bool _hover;
    private bool _keyboard;
    private int _revision;

    internal StackPanel Buttons { get; } = new() { Orientation = Orientation.Horizontal };

    static RowActions() => AffectsRender<RowActions>(SurfaceProperty, OutlineProperty);

    internal RowActions()
    {
        Child = Buttons;
        Margin = new Thickness(0, 0, 4, 0);
        this.Bind(OutlineProperty, this.GetResourceObservable("FrameLine"));
        HorizontalAlignment = HorizontalAlignment.Right;
        VerticalAlignment = VerticalAlignment.Center;
        RenderTransform = _slide;
        Opacity = 0;
        IsHitTestVisible = false;
        this.Bind(SurfaceProperty, this.GetResourceObservable("Panel"));
        GotFocus += (_, e) =>
        {
            _keyboard = e.NavigationMethod is NavigationMethod.Tab or NavigationMethod.Directional;
            Reveal();
        };
        LostFocus += (_, _) =>
        {
            _keyboard = false;
            Reveal();
        };
    }

    internal static Button PinButton(Action click)
    {
        Button button = Ui.Button("", click, "pin");
        button.Content = new Avalonia.Controls.Shapes.Path
        {
            Width = 16,
            Height = 16,
            IsHitTestVisible = false,
            Data = PinShape,
            StrokeThickness = 1.45,
            StrokeJoin = PenLineJoin.Round,
            StrokeLineCap = PenLineCap.Round
        };
        return button;
    }

    public override void Render(DrawingContext context)
    {
        if (Bounds.Width < 2 || Bounds.Height < 2)
        {
            return;
        }
        Rect bounds = new(0.5, 0.5, Bounds.Width - 1, Bounds.Height - 1);
        IBrush? stroke = GetValue(OutlineProperty);
        context.DrawRectangle(GetValue(SurfaceProperty), new Pen(stroke, 1), bounds, 9, 9);
        if (Buttons.Children.Count == 2 && Buttons.Children[0].IsVisible && Buttons.Children[1].IsVisible)
        {
            double x = Buttons.Children[0].Bounds.Width;
            context.DrawRectangle(stroke, null, new Rect(x - 0.5, (Bounds.Height - 14) / 2, 1, 14));
        }
    }

    internal void Hover(bool value)
    {
        _hover = value;
        Reveal();
    }

    internal void Reset(bool hovered)
    {
        _revision++;
        _keyboard = false;
        _hover = hovered;
        IsHitTestVisible = hovered;
        SetProgress(hovered ? 1 : 0);
    }

    private void Reveal()
    {
        bool show = _hover || _keyboard;
        if (show == IsHitTestVisible)
        {
            return;
        }
        IsHitTestVisible = show;
        int revision = ++_revision;
        double start = Opacity;
        double target = show ? 1 : 0;
        if (start == target || !Motion.Enabled(this))
        {
            SetProgress(target);
            return;
        }
        Motion.Run(this, MessageMetrics.TransitionMilliseconds,
            progress => SetProgress(start + (target - start) * progress), () => revision == _revision);
    }

    private void SetProgress(double value)
    {
        _slide.X = (1 - value) * MessageMetrics.ActionSlide;
        Opacity = value;
    }
}
