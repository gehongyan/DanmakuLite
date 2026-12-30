using Avalonia.Automation;
using DanmakuLite.Desktop.Shell;
using DanmakuLite.Services.Rooms;

namespace DanmakuLite.Desktop.Views.Composer;

internal sealed class ComposerToolbar
{
    private readonly ClientContext _context;
    private readonly ChatViewModel _model;
    private readonly DraftCounter _counter;
    private readonly Action _closeEmoji;
    private readonly Action _compose;
    private readonly TextBlock _tag = Ui.Glyph("\uE8EC");
    private readonly Border _stripe;
    private ComposerSession? _session;
    private ComposerFlyout? _flyout;
    private ContextMenu? _more;
    private ComposerBadge? _badge;
    private FanMedal? _display;
    private double _width;
    private double _badgeWidth;
    private bool _loggedIn;
    private bool _translation;
    private bool _ready;

    internal Button Medal { get; }
    internal Button Style { get; }
    internal Button Like { get; }
    internal Button More { get; }

    internal ComposerToolbar(ClientContext context, ChatViewModel model, DraftCounter counter,
        Action closeEmoji, Action compose)
    {
        _context = context;
        _model = model;
        _counter = counter;
        _closeEmoji = closeEmoji;
        _compose = compose;
        Medal = Tool("切换粉丝灯牌", () => Open(false));
        Medal.Classes.Add("composer-medal");
        Style = Tool("弹幕颜色和位置", () => Open(true));
        Like = Tool("为主播点赞", () => _ = _session?.Likes.TapAsync());
        More = Tool("更多操作", OpenMore);
        More.Content = Ui.Glyph("\uE712");
        Ui.Hint(More, "更多操作");
        ToolTip.SetShowOnDisabled(Medal, true);
        ToolTip.SetShowOnDisabled(Like, true);
        Like.Content = Ui.Glyph("\uE8E1");
        TextBlock letter = Ui.Text("A");
        letter.FontFamily = new FontFamily("Segoe UI");
        letter.FontSize = 14;
        letter.FontWeight = FontWeight.SemiBold;
        letter.HorizontalAlignment = HorizontalAlignment.Center;
        _stripe = new Border
        {
            Width = 15,
            Height = 4,
            CornerRadius = new CornerRadius(2),
            BorderThickness = new Thickness(.7)
        };
        _stripe.Bind(Border.BorderBrushProperty, _stripe.GetResourceObservable("FrameLine"));
        Style.Content = Ui.Stack(0, letter, _stripe);
    }

    private static Button Tool(string name, Action click)
    {
        Button button = Ui.Button("", click, "icon");
        button.Focusable = false;
        button.Width = ComposerLayout.IconWidth;
        button.IsVisible = false;
        AutomationProperties.SetName(button, name);
        return button;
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
            _badge = display == null ? null : new ComposerBadge(display, _model, _context.Images)
            {
                IsHitTestVisible = false
            };
            _badgeWidth = _badge == null ? 0 : Math.Ceiling(_badge.NaturalWidth()) + 6;
        }
        ToolTip.SetTip(Medal, _session?.Medals.Hint);
        Arrange(_width);
    }

    private void UpdateStyle()
    {
        if (_session is { Styles: var styles })
        {
            ToolTip.SetTip(Style, styles.Hint);
            _stripe.Background = StylePicker.Swatch(styles.Current.Color);
        }
    }

    private void UpdateLike()
    {
        if (_session is { Likes: var likes })
        {
            Like.IsEnabled = likes.Enabled;
            ToolTip.SetTip(Like, likes.Hint);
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
        More.IsEnabled = Style.IsEnabled = ready;
        Arrange(_width);
    }

    internal void Arrange(double width)
    {
        _width = width;
        bool enabled = _session != null && _loggedIn;
        ComposerLayout layout = ComposerLayout.Fit(width, _badgeWidth, _translation, Options);
        Medal.IsEnabled = _ready && _session?.Medals.Restriction == null;
        Medal.IsVisible = enabled && layout.ShowMedal;
        Medal.Content = enabled && layout.FullMedal ? _badge : _tag;
        Medal.Width = layout.FullMedal ? _badgeWidth : ComposerLayout.IconWidth;
        Like.IsVisible = enabled && Options.Like && !layout.ShowMore;
        Style.IsVisible = enabled && Options.Style && !layout.ShowMore;
        More.IsVisible = enabled && layout.ShowMore;
        _counter.Arrange(enabled ? width - layout.Width : width);
    }

    private void OpenMore()
    {
        if (_session is not { } session || !_ready)
        {
            return;
        }

        Close();
        _closeEmoji();
        List<Control> choices = [];
        if (Options.Medal && !Medal.IsVisible)
        {
            MenuItem medal = Ui.Menu("粉丝灯牌", () => Open(false), "\uE8EC", session.Medals.Restriction == null);
            ToolTip.SetShowOnDisabled(medal, true);
            Ui.Hint(medal, session.Medals.Hint);
            choices.Add(medal);
        }
        if (Options.Style)
        {
            choices.Add(Ui.Menu("弹幕样式", () => Open(true), "\uE8D2"));
        }
        if (Options.Like)
        {
            choices.Add(Ui.Menu("为主播点赞", () => _ = session.Likes.TapAsync(), "\uE8E1", session.Likes.Enabled));
        }
        _more = new ContextMenu { ItemsSource = choices, Placement = PlacementMode.TopEdgeAlignedRight };
        _more.Open(More);
    }

    private void Open(bool style)
    {
        if (_session == null || !_ready || !style && _session.Medals.Restriction != null)
        {
            return;
        }

        Button source = style ? Style : Medal;
        if (!source.IsVisible)
        {
            source = More;
        }
        if (_flyout is { IsOpen: true } open && open.OverlayInputPassThroughElement == source)
        {
            Close();
            return;
        }

        Close();
        _closeEmoji();
        ComposerMenu menu = style ? new ComposerMenu(_session.Styles)
            : new ComposerMenu(_session.Medals, _model, _context.Images);
        ComposerFlyout flyout = new(menu, source != Medal) { OverlayInputPassThroughElement = source };
        _flyout = flyout;
        menu.Dismiss += () =>
        {
            Close();
            _compose();
        };
        flyout.Closed += (_, _) =>
        {
            menu.Detach();
            if (_flyout == flyout)
            {
                _flyout = null;
            }
        };
        menu.Open();
        flyout.ShowAt(source);
        Motion.FadeIn(menu);
    }

    internal void Close()
    {
        _more?.Close();
        _more = null;
        _flyout?.Hide();
        _flyout = null;
    }
}
