using System.Windows.Controls.Primitives;
using DanmakuLite.Controls;
using DanmakuLite.Models.Settings;
using DanmakuLite.Services.Rooms;

namespace DanmakuLite.Views.Messages;

internal sealed class ComposerToolbar
{
    private readonly ChatComposer _view;
    private readonly DraftCounter _counter;
    private readonly TextBlock _tag = new()
    {
        Text = "\uE8EC",
        FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
        FontSize = 16
    };
    private ComposerSession? _session;
    private ComposerMenu? _menu;
    private ContextMenu? _more;
    private MedalBadge? _badge;
    private FanMedal? _display;
    private double _width;
    private double _badgeWidth;
    private bool _loggedIn;
    private bool _translation;
    private bool _ready;

    internal ComposerToolbar(ChatComposer view, DraftCounter counter)
    {
        _view = view;
        _counter = counter;
        view.MedalButton.Click += (_, _) => Open(false);
        view.StyleButton.Click += (_, _) => Open(true);
        view.LikeButton.Click += (_, _) => _ = _session?.Likes.TapAsync();
        view.MoreButton.Click += (_, _) => OpenMore();
        view.ToolsPopup.CustomPopupPlacementCallback = Place;
        view.ToolsPopup.Closed += (_, _) =>
        {
            if (!view.ToolsPopup.IsOpen)
            {
                ReleaseMenu();
            }
        };
    }

    internal void Bind(ComposerSession? session)
    {
        Close();
        if (_session != null)
        {
            _session.Medals.Changed -= UpdateMedal;
            _session.Styles.Changed -= UpdateStyle;
            _session.Likes.Changed -= UpdateLike;
        }

        _session = session;
        if (session != null)
        {
            session.Medals.Changed += UpdateMedal;
            session.Styles.Changed += UpdateStyle;
            session.Likes.Changed += UpdateLike;
            UpdateStyle();
            UpdateLike();
        }
        UpdateMedal();
    }

    private void UpdateMedal()
    {
        FanMedal? display = _session?.Medals.Current?.Display;
        if (display != _display)
        {
            _display = display;
            _badge = display == null ? null : new MedalBadge(display) { Margin = default, IsHitTestVisible = false };
            _badge?.Measure(new Size(double.PositiveInfinity, 24));
            _badgeWidth = _badge == null ? 0 : Math.Ceiling(_badge.DesiredSize.Width) + 6;
        }
        _view.MedalButton.ToolTip = _session?.Medals.Hint;
        Arrange(_width);
    }

    private void UpdateStyle()
    {
        if (_session is { Styles: var style })
        {
            _view.StyleButton.ToolTip = style.Hint;
            _view.ColorStripe.Background = StylePicker.Swatch(style.Current.Color);
        }
    }

    private void UpdateLike()
    {
        if (_session is { Likes: var likes })
        {
            _view.LikeButton.IsEnabled = likes.Enabled;
            _view.LikeButton.ToolTip = likes.Hint;
        }
    }

    internal ComposerOptions Options { get; private set; } = new();

    internal void SetOptions(ComposerOptions options)
    {
        Options = options;
        _counter.ShowCount = options.Counter;
        _counter.Render();
        Arrange(_width);
    }

    internal void SetState(bool loggedIn, bool ready, bool translation)
    {
        if ((_loggedIn, _ready, _translation) == (loggedIn, ready, translation))
        {
            return;
        }
        (_loggedIn, _ready, _translation) = (loggedIn, ready, translation);
        _view.MoreButton.IsEnabled = _view.StyleButton.IsEnabled = ready;
        Arrange(_width);
    }

    internal void Arrange(double width)
    {
        _width = width;
        bool enabled = _session != null && _loggedIn;
        ComposerLayout layout = ComposerLayout.Fit(width, _badgeWidth, _translation, Options);
        _view.MedalButton.IsEnabled = _ready && _session?.Medals.Restriction == null;
        _view.MedalButton.Visibility = enabled && layout.ShowMedal ? Visibility.Visible : Visibility.Collapsed;
        _view.MedalButton.Content = enabled && layout.FullMedal ? _badge : _tag;
        _view.MedalButton.Width = layout.FullMedal ? _badgeWidth : ComposerLayout.IconWidth;
        bool actions = enabled && !layout.ShowMore;
        _view.LikeButton.Visibility = actions && Options.Like ? Visibility.Visible : Visibility.Collapsed;
        _view.StyleButton.Visibility = actions && Options.Style ? Visibility.Visible : Visibility.Collapsed;
        _view.MoreButton.Visibility = enabled && layout.ShowMore ? Visibility.Visible : Visibility.Collapsed;
        _counter.Arrange(enabled ? width - layout.Width : width);
    }

    private void OpenMore()
    {
        if (_session is not { } session || !_ready)
        {
            return;
        }

        _view.ClosePicker();
        ContextMenu menu = new() { PlacementTarget = _view.MoreButton, Placement = PlacementMode.Top };
        menu.SetResourceReference(FrameworkElement.StyleProperty, "ActionMenu");
        if (Options.Medal && _view.MedalButton.Visibility != Visibility.Visible)
        {
            MenuItem medal = Add("粉丝灯牌", "\uE8EC", () => Open(false), session.Medals.Restriction == null);
            ToolTipService.SetShowOnDisabled(medal, true);
            medal.ToolTip = session.Medals.Hint;
        }
        if (Options.Style)
        {
            Add("弹幕样式", "\uE8D2", () => Open(true));
        }
        if (Options.Like)
        {
            Add("为主播点赞", "\uE8E1", () => _ = session.Likes.TapAsync(), session.Likes.Enabled);
        }
        _more = menu;
        menu.IsOpen = _view.IsVisible;

        MenuItem Add(string title, string icon, Action click, bool enabled = true)
        {
            MenuItem item = new() { Header = title, Icon = icon, IsEnabled = enabled };
            item.Click += (_, _) =>
            {
                if (_session == session)
                {
                    click();
                }
            };
            menu.Items.Add(item);
            return item;
        }
    }

    private void Open(bool style)
    {
        if (_session == null || !_ready || !style && _session.Medals.Restriction != null)
        {
            return;
        }
        _view.ClosePicker();
        ComposerMenu menu = style ? new ComposerMenu(_session.Styles) : new ComposerMenu(_session.Medals);
        _menu = menu;
        menu.Dismiss += () =>
        {
            Close();
            _view.Compose();
        };
        Button source = style ? _view.StyleButton : _view.MedalButton;
        _view.ToolsPopup.PlacementTarget = source.Visibility == Visibility.Visible ? source : _view.MoreButton;
        _view.ToolsPopup.Child = menu;
        _view.ToolsPopup.IsOpen = _view.IsVisible;
        menu.Open();
    }

    private CustomPopupPlacement[] Place(Size panel, Size button, Point offset)
    {
        double gap = 4 * VisualTreeHelper.GetDpi(_view).DpiScaleY;
        double x = _view.ToolsPopup.PlacementTarget == _view.MedalButton ? 0 : button.Width - panel.Width;
        return
        [
            new(new Point(x, -panel.Height - gap), PopupPrimaryAxis.Horizontal),
            new(new Point(x, button.Height + gap), PopupPrimaryAxis.Horizontal)
        ];
    }

    internal void Close()
    {
        if (_more != null)
        {
            _more.IsOpen = false;
            _more = null;
        }
        _view.ToolsPopup.IsOpen = false;
        ReleaseMenu();
    }

    private void ReleaseMenu()
    {
        _menu?.Detach();
        _menu = null;
        _view.ToolsPopup.Child = null;
    }
}
