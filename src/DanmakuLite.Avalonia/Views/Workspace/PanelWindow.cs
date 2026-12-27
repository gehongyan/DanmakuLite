namespace DanmakuLite.Desktop.Views.Workspace;

internal sealed class PanelWindow : Window
{
    private readonly Border _backdrop;
    private readonly FloatingPane _saved;
    private bool _retiring;
    private bool _ready;

    internal event Action? DockRequested;
    internal event Action<FloatingPane>? Moved;

    internal PanelWindow(Window owner, FloatingPane pane, Control surface, string name)
    {
        _saved = pane;
        Title = $"浮幕 · {name}";
        ShowActivated = false;
        ShowInTaskbar = false;
        Icon = owner.Icon;
        MinWidth = 244;
        MinHeight = 132;
        Width = pane.Width;
        Height = pane.Height;
        TransparencyLevelHint = [WindowTransparencyLevel.Transparent];
        Background = Brushes.Transparent;
        Palette.SetTextRendering(this);
        _backdrop = new Border { Child = surface };
        Content = _backdrop;
        PixelPoint start = PixelPoint.FromPoint(new Point(pane.Left, pane.Top), owner.RenderScaling);
        if (owner.Screens.ScreenFromPoint(start) is { } screen)
        {
            WindowStartupLocation = WindowStartupLocation.Manual;
            PixelRect area = screen.WorkingArea;
            Width = Math.Min(Width, area.Width / screen.Scaling);
            Height = Math.Min(Height, area.Height / screen.Scaling);
            Position = new PixelPoint(Math.Clamp(start.X, area.X, Math.Max(area.X, area.Right - 160)),
                Math.Clamp(start.Y, area.Y, Math.Max(area.Y, area.Bottom - 64)));
        }
        else
        {
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
        }
        Opened += (_, _) => _ready = true;
        PositionChanged += (_, _) => UpdateBounds();
        SizeChanged += (_, _) => UpdateBounds();
    }

    internal void Apply(AppSettings settings)
    {
        Topmost = settings.OnTop;
        _backdrop.Background = Palette.Fade(Palette.Current.Surface, (int)Math.Round(settings.Opacity * 2.55));
        if (_backdrop.Child != null)
        {
            _backdrop.Child.Opacity = settings.ForegroundOpacity / 100d;
        }
    }

    private void UpdateBounds()
    {
        if (!_ready || _retiring || !IsVisible || WindowState != WindowState.Normal || Bounds.Width < 1)
        {
            return;
        }
        Point location = Position.ToPoint(RenderScaling);
        Moved?.Invoke(_saved with
        {
            Left = location.X,
            Top = location.Y,
            Width = Bounds.Width,
            Height = Bounds.Height
        });
    }

    internal void Retire()
    {
        _retiring = true;
        Close();
    }

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        if (!_retiring && e.CloseReason == WindowCloseReason.WindowClosing)
        {
            e.Cancel = true;
            Dispatcher.UIThread.Post(() =>
            {
                if (!_retiring)
                {
                    DockRequested?.Invoke();
                }
            });
        }
        base.OnClosing(e);
    }
}
