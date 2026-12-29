namespace DanmakuLite.Desktop.Shell;

// 选房页和聊天页共用位置，只有普通聊天窗口可以写回偏好尺寸。
internal sealed class WindowPlacement(Window window, AppSettings settings)
{
    private bool _chat;
    private bool _temporary;
    private bool _arranging;
    private double _captionMinimum;
    private IDisposable? _captionConstraint;
    private PixelPoint? _normalOrigin;
    private Size _normalSize;

    internal void Initialize()
    {
        double scale = window.Screens.Primary?.Scaling ?? 1;
        window.Width = AppSettings.DefaultWidth;
        window.Height = AppSettings.DefaultHeight;
        window.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        if (settings.Left is { } x && settings.Top is { } y)
        {
            PixelPoint point = PixelPoint.FromPoint(new Point(x, y), scale);
            if (window.Screens.ScreenFromPoint(point) is { } display)
            {
                window.WindowStartupLocation = WindowStartupLocation.Manual;
                window.Position = Constrain(point, display.WorkingArea, window.Width, window.Height, display.Scaling);
            }
        }
    }

    internal bool Record()
    {
        if (_temporary || _arranging || window.WindowState != WindowState.Normal || !window.IsVisible
            || !double.IsFinite(window.Width) || !double.IsFinite(window.Height))
        {
            return false;
        }

        Point point = window.Position.ToPoint(window.RenderScaling);
        double width = _chat ? window.Width : settings.Width;
        double height = !_chat || _captionMinimum > settings.Height && window.Height <= _captionMinimum
            ? settings.Height : window.Height;
        if (settings.Left == point.X && settings.Top == point.Y
            && settings.Width == width && settings.Height == height)
        {
            return false;
        }

        settings.Left = point.X;
        settings.Top = point.Y;
        settings.Width = width;
        settings.Height = height;
        return true;
    }

    internal void SetCaptionMinimum(double minimum)
    {
        if (!_chat || _arranging || _captionMinimum == minimum)
        {
            return;
        }

        _arranging = true;
        try
        {
            // 临时约束只在字幕显示期间生效。撤销时恢复样式，也不把自动增高写成用户的窗口高度。
            _captionMinimum = minimum;
            _captionConstraint?.Dispose();
            _captionConstraint = minimum > window.MinHeight
                ? window.SetValue(Window.MinHeightProperty, minimum, Avalonia.Data.BindingPriority.StyleTrigger)
                : null;
            double height = Math.Max(settings.Height, window.MinHeight);
            if (window.Height != height)
            {
                window.Height = height;
            }
        }
        finally
        {
            _arranging = false;
        }
    }

    internal void SetMiniHistory(MiniCaptionLayout layout)
    {
        if (layout.Expanded)
        {
            // 展开时改为系统调整窗口尺寸，避免内容高度与用户拖动互相覆盖。
            window.SizeToContent = SizeToContent.Manual;
            window.MinHeight = layout.MinimumWindowHeight;
            window.Height = layout.WindowHeight;
        }
        else
        {
            window.MinHeight = MiniCaptionLayout.ComposerHeight;
            window.Height = MiniCaptionLayout.ComposerHeight;
            window.SizeToContent = SizeToContent.Height;
        }
    }

    internal void Arrange(Screen page, bool mini)
    {
        bool chat = page == Screen.Chat && !mini;
        if (!chat)
        {
            SetCaptionMinimum(0);
        }
        bool temporary = mini || page is Screen.Settings or Screen.Login;
        if (!temporary && !_temporary && chat == _chat)
        {
            return;
        }

        if (!_temporary)
        {
            Record();
            _normalOrigin = window.Position;
            _normalSize = new Size(window.Width, window.Height);
        }

        _arranging = true;
        try
        {
            _temporary = temporary;
            _chat = chat;
            var display = window.Screens.ScreenFromWindow(window) ?? window.Screens.Primary;
            PixelRect work = display?.WorkingArea ?? new PixelRect(0, 0, 1440, 900);
            double scale = display?.Scaling ?? 1;
            double width = settings.Width;
            double height = settings.Height;
            // 撤销上一页的临时尺寸，让普通窗口重新采用样式或类型默认值。
            window.ClearValue(Window.MinWidthProperty);
            window.ClearValue(Window.MinHeightProperty);
            window.SizeToContent = SizeToContent.Manual;
            if (page is Screen.Rooms or Screen.Login)
            {
                width = AppSettings.DefaultWidth;
                height = AppSettings.DefaultHeight;
            }
            else if (page == Screen.Settings)
            {
                width = Math.Max(826, width);
                height = Math.Max(710, height);
                window.MinWidth = 338;
                window.MinHeight = 298;
            }
            else if (mini)
            {
                width = Math.Clamp(width, 280, 460);
                height = MiniCaptionLayout.ComposerHeight;
                window.MinHeight = height;
            }

            PixelPoint origin = _normalOrigin ?? window.Position;
            if (temporary)
            {
                width = Math.Min(width, work.Width / scale);
                height = Math.Min(height, work.Height / scale);
                int dx = (int)Math.Round((_normalSize.Width - width) * scale / 2);
                int dy = (int)Math.Round((_normalSize.Height - height) * scale * (mini ? 1 : 0.5));
                origin = new PixelPoint(origin.X + dx, origin.Y + dy);
            }
            else
            {
                var original = window.Screens.ScreenFromPoint(origin);
                work = original?.WorkingArea ?? work;
                scale = original?.Scaling ?? scale;
                _normalOrigin = null;
            }

            window.Width = width;
            window.Height = height;
            window.Position = Constrain(origin, work, width, height, scale);
            // 迷你模式只为字幕和草稿译文增加高度，不把变化写回普通窗口。
            if (mini)
            {
                window.SizeToContent = SizeToContent.Height;
            }
        }
        finally
        {
            _arranging = false;
        }
    }

    internal void Reset()
    {
        settings.Width = AppSettings.DefaultWidth;
        settings.Height = AppSettings.DefaultHeight;
        settings.CaptionHistoryHeight = 0;
        settings.MiniCaptionHistoryHeight = 0;
        var screen = window.Screens.ScreenFromWindow(window) ?? window.Screens.Primary;
        PixelRect work = screen?.WorkingArea ?? new PixelRect(0, 0, 1440, 900);
        double scale = screen?.Scaling ?? 1;
        PixelPoint point = new(
            work.X + (int)((work.Width - settings.Width * scale) / 2),
            work.Y + (int)((work.Height - settings.Height * scale) / 2));
        settings.Left = point.X / scale;
        settings.Top = point.Y / scale;
        if (_temporary)
        {
            _normalOrigin = point;
            _normalSize = new Size(settings.Width, settings.Height);
        }
        else
        {
            window.Width = settings.Width;
            window.Height = settings.Height;
            window.Position = point;
        }
    }

    internal static PixelPoint Constrain(PixelPoint point, PixelRect work, double width, double height, double scale)
    {
        int right = Math.Max(work.X, work.Right - (int)Math.Ceiling(width * scale));
        int bottom = Math.Max(work.Y, work.Bottom - (int)Math.Ceiling(height * scale));
        return new PixelPoint(Math.Clamp(point.X, work.X, right), Math.Clamp(point.Y, work.Y, bottom));
    }
}
