using Avalonia.Automation;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Primitives;
using DanmakuLite.Desktop.Shell;
using Path = Avalonia.Controls.Shapes.Path;

namespace DanmakuLite.Desktop.Views.Feed;

/// <summary>进场预览使用整行换行，极小窗口始终为弹幕保留一行。</summary>
internal sealed class ArrivalStrip : ScrollViewer
{
    private readonly Grid _row;
    private readonly Border _anchor = Badge("主播", "OnMint", "Mint");
    private readonly Border _level = Badge("", "Gold", "GoldPanel");
    private readonly Run _name = new() { FontWeight = FontWeight.SemiBold };
    private readonly TextBlock _action = new OverlayText { Margin = new Thickness(5, 0, 0, 0) };
    private LiveMessage? _current;
    private bool _menu;

    static ArrivalStrip()
    {
        FocusableProperty.OverrideDefaultValue<ArrivalStrip>(false);
        HorizontalScrollBarVisibilityProperty.OverrideDefaultValue<ArrivalStrip>(ScrollBarVisibility.Disabled);
        VerticalScrollBarVisibilityProperty.OverrideDefaultValue<ArrivalStrip>(ScrollBarVisibility.Auto);
    }

    protected override Type StyleKeyOverride => typeof(ScrollViewer);

    internal ArrivalStrip(DesktopActions desktop, ChatViewModel show)
    {
        Path icon = new()
        {
            Data = Geometry.Parse("M1 7 H10 M7 4 L10 7 L7 10 M6 1 H13 V13 H6"),
            StrokeThickness = 1.4,
            StrokeJoin = PenLineJoin.Round,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(1, 0, 7, 0)
        };
        icon.Bind(Path.StrokeProperty, icon.GetResourceObservable("Mint"));
        _name.Bind(TextElement.ForegroundProperty, this.GetResourceObservable("Mint"));
        _action.Bind(TextBlock.ForegroundProperty, _action.GetResourceObservable("Muted"));
        _level.BorderThickness = new Thickness(1);
        _level.Padding = new Thickness(4, 0);
        _level.Bind(Border.BorderBrushProperty, _level.GetResourceObservable("GoldLine"));
        TextBlock text = new OverlayText
        {
            TextWrapping = TextWrapping.Wrap,
            VerticalAlignment = VerticalAlignment.Center,
            Inlines =
            [
                new InlineUIContainer(Ui.Inline(0, _anchor, _level)) { BaselineAlignment = BaselineAlignment.Center },
                _name,
                new InlineUIContainer(_action) { BaselineAlignment = BaselineAlignment.Center }
            ]
        };
        _row = Ui.Row("Auto,*", icon, text);
        _row.HorizontalAlignment = HorizontalAlignment.Left;
        _row.PointerEntered += (_, _) => SetHover();
        _row.PointerExited += (_, _) => SetHover();
        _row.ContextRequested += (_, e) =>
        {
            if (_current == null)
            {
                return;
            }
            e.Handled = true;
            if (Ui.OpenMenu(_row, desktop.MessageMenu(_current, show.ShowNickname)) is { } menu)
            {
                _menu = true;
                SetHover();
                menu.Closed += (_, _) =>
                {
                    _menu = false;
                    SetHover();
                };
            }
        };
        Content = _row;
    }

    private void SetHover() => _row.Background = _row.IsPointerOver || _menu
        ? Palette.Current.MessageHover : Brushes.Transparent;

    internal void Show(LiveMessage? entry, FeedController feed, bool compact, bool strip)
    {
        if (!ReferenceEquals(_current, entry))
        {
            Offset = default;
        }
        _current = entry;
        IsVisible = entry != null && !strip;
        if (entry == null)
        {
            _name.Text = _action.Text = "";
            AutomationProperties.SetName(_row, "");
            return;
        }

        ChatViewModel show = feed.Model;
        FontSize = show.TextSize;
        _row.Margin = compact ? new Thickness(9, 1, 10, 0) : new Thickness(13, 2, 14, 0);
        SetHover();
        _name.Text = show.ShowNickname && !string.IsNullOrWhiteSpace(entry.Nickname) ? entry.Nickname : "";
        _anchor.IsVisible = ChatLine.IsFromAnchor(entry, feed.AnchorId);
        _level.IsVisible = show.ShowWealthLevel && !entry.IsAnonymous && entry.WealthLevel > 0;
        if (_level.IsVisible && _level.Child is TextBlock level)
        {
            level.Text = $"Lv.{entry.WealthLevel}";
            Ui.Hint(_level, $"消费等级 {entry.WealthLevel} 级");
        }

        bool unnamed = string.IsNullOrEmpty(_name.Text) && !_anchor.IsVisible;
        _action.Text = entry.Event == LiveEventKind.GuardEntry
            ? unnamed ? "有大航海成员进场" : "大航海进场"
            : compact && (_anchor.IsVisible || _level.IsVisible)
                ? unnamed ? "有观众进场" : "进场"
                : unnamed ? "有观众进入了直播间" : "进入了直播间";
        AutomationProperties.SetName(_row, $"{_name.Text} {_action.Text}".TrimStart());
    }

    private static Border Badge(string label, string foreground, string background)
    {
        TextBlock text = new OverlayText { Text = label, FontSize = 11, FontWeight = FontWeight.SemiBold };
        text.Bind(TextBlock.ForegroundProperty, text.GetResourceObservable(foreground));
        Border badge = new()
        {
            Child = text,
            CornerRadius = new CornerRadius(5),
            Padding = new Thickness(5, 1),
            Margin = new Thickness(0, 0, 5, 0),
            VerticalAlignment = VerticalAlignment.Center
        };
        badge.Bind(Border.BackgroundProperty, badge.GetResourceObservable(background));
        return badge;
    }

    protected override Size MeasureOverride(Size availableSize) =>
        base.MeasureOverride(new Size(availableSize.Width, Math.Max(0, availableSize.Height - 36)));
}
