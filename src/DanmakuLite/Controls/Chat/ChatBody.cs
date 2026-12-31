using System.ComponentModel;
using System.Windows.Automation;
using System.Windows.Data;
using System.Windows.Documents;
using DanmakuLite.Presentation;
using DanmakuLite.ViewModels;

using DanmakuLite.Services.Diagnostics;

namespace DanmakuLite.Controls;

// 弹幕正文由 WPF 字体排版器直接绘制。交互仍由原来的列表行、灯牌和消息菜单处理。
internal sealed class ChatBody : Panel
{
    private ChatViewModel? _options;
    private ChatTextDrawing? _drawing;
    private EmoticonImage? _sticker;
    private double _senderTop;

    internal double FirstLineCenter => _sticker != null && _rich?.Inlines.Count == 0
        ? RenderSize.Height / 2 : _senderTop + (_rich?.FirstLineCenter ?? (_drawing?.FirstHeight ?? 0) / 2);

    private MessageText? _rich;
    private WealthBadge? _wealth;
    private MedalBadge? _medal;
    private MessageBadge? _admin;
    private TitleBadge? _title;
    private bool _showMedalLevel;
    private bool _showGuardIcon;
    private bool _dirty = true;
    private double _width;
    private double _indent;
    private double _badgeHeight;
    private Size _size;

    public static readonly DependencyProperty NicknameBrushProperty = DependencyProperty.Register(
        nameof(NicknameBrush), typeof(Brush), typeof(ChatBody),
        new FrameworkPropertyMetadata(Brushes.Gray, LayoutChanged));

    public static readonly DependencyProperty TranslationProperty = DependencyProperty.Register(
        nameof(Translation), typeof(string), typeof(ChatBody), new FrameworkPropertyMetadata(null, LayoutChanged));

    public Brush NicknameBrush
    {
        get => (Brush)GetValue(NicknameBrushProperty);
        set => SetValue(NicknameBrushProperty, value);
    }

    public string? Translation
    {
        get => (string?)GetValue(TranslationProperty);
        set => SetValue(TranslationProperty, value);
    }

    public Style? RichStyle { get; set; }

    public ChatViewModel? Options
    {
        get => _options;
        set
        {
            if (_options != null)
            {
                PropertyChangedEventManager.RemoveHandler(_options, OptionsChanged, "");
            }
            _options = value;
            if (value != null)
            {
                PropertyChangedEventManager.AddHandler(value, OptionsChanged, "");
            }
            Refresh();
        }
    }

    internal string? DrawnText => _drawing?.Text;

    public ChatBody()
    {
        DataContextChanged += (_, _) => Refresh();
    }

    private static void LayoutChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e) =>
        ((ChatBody)sender).Refresh();

    private void OptionsChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(ChatViewModel.ShowMedals) or nameof(ChatViewModel.ShowMedalLevel)
            or nameof(ChatViewModel.ShowNickname) or nameof(ChatViewModel.ShowWealthLevel)
            or nameof(ChatViewModel.ShowRoomAdmin) or nameof(ChatViewModel.ShowUserTitle)
            or nameof(ChatViewModel.ShowGuardIcon)
            or nameof(ChatViewModel.ShowEmoticons) or null or "")
        {
            Refresh();
        }
    }

    private void Refresh()
    {
        _dirty = true;
        InvalidateMeasure();
        InvalidateVisual();
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        Refresh();
    }

    protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.Property == TextElement.FontSizeProperty || e.Property == TextElement.FontFamilyProperty
            || e.Property == TextElement.FontWeightProperty || e.Property == TextElement.FontStyleProperty
            || e.Property == TextElement.FontStretchProperty || e.Property == TextElement.ForegroundProperty
            || e.Property == TextOptions.TextFormattingModeProperty || e.Property == LanguageProperty
            || e.Property == FlowDirectionProperty)
        {
            Refresh();
        }
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        if (DataContext is not ChatLine line || Options is not { } options)
        {
            ClearContent();
            return default;
        }
        double width = availableSize.Width;
        double size = TextElement.GetFontSize(this);
        if (line.Kind != MessageKind.Chat || line.Event == LiveEventKind.Mirror || line.IsAnchor
            || line.Translation != null || options.ShowEmoticons && line.Emoticons is { Count: > 0 }
            || !double.IsFinite(width) || width < size || FlowDirection == FlowDirection.RightToLeft
            || line.Text.Length > 4096 || line.Nickname.Length > 256 || line.Text.AsSpan().ContainsAny('\n', '\r')
            || line.Nickname.AsSpan().ContainsAny('\n', '\r'))
        {
            return MeasureRich(availableSize, line.StandaloneSticker(options));
        }

        if (_rich != null)
        {
            if (!_dirty && _width == width)
            {
                return MeasureRich(availableSize);
            }
            ClearContent();
        }
        if (_dirty)
        {
            UpdateBadges(line, options);
        }
        double indent = 0;
        double height = 0;
        foreach (UIElement badge in InternalChildren)
        {
            badge.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            indent += badge.DesiredSize.Width;
            height = Math.Max(height, badge.DesiredSize.Height);
        }

        if (indent + size > width)
        {
            return MeasureRich(availableSize);
        }
        // 复用的徽章可能在下一轮测量才获得新宽度，不能只看外层视口。
        if (_dirty || _width != width || _indent != indent || _badgeHeight != height)
        {
            _drawing ??= new ChatTextDrawing();
            ChatRunProperties body = CreateRun(TextElement.GetForeground(this), TextElement.GetFontWeight(this), size);
            ChatRunProperties sender = CreateRun(NicknameBrush, FontWeights.SemiBold, size);
            ChatTextSource source = new(options.ShowNickname ? line.Nickname : "",
                options.ShowNickname ? line.Text : line.TextWithoutNames, sender, body);
            _size = _drawing.Format(source, body, indent, height, width, TextOptions.GetTextFormattingMode(this));
            _width = width;
            _indent = indent;
            _badgeHeight = height;
            _dirty = false;
            InvalidateVisual();
        }
        return _size;
    }

    private ChatRunProperties CreateRun(Brush brush, FontWeight weight, double size)
    {
        Typeface face = new(TextElement.GetFontFamily(this), TextElement.GetFontStyle(this), weight,
            TextElement.GetFontStretch(this));
        return new ChatRunProperties(face, size, brush, VisualTreeHelper.GetDpi(this).PixelsPerDip,
            Language.GetSpecificCulture());
    }

    private void UpdateBadges(ChatLine line, ChatViewModel options)
    {
        if (options.ShowWealthLevel && line.WealthLevel > 0)
        {
            if (_wealth == null)
            {
                _wealth = MessageBadge.Wealth(line.WealthLevel);
                Children.Insert(0, _wealth);
            }
            else
            {
                _wealth.SetWealthLevel(line.WealthLevel);
            }
        }
        else if (_wealth != null)
        {
            Children.Remove(_wealth);
            _wealth = null;
        }

        FanMedal? medal = options.ShowMedals ? line.Medal : null;
        if (_medal != null && (medal == null || _showMedalLevel != options.ShowMedalLevel
            || _showGuardIcon != options.ShowGuardIcon || !_medal.TryUpdate(medal)))
        {
            Children.Remove(_medal);
            _medal = null;
        }
        if (medal != null && _medal == null)
        {
            _showMedalLevel = options.ShowMedalLevel;
            _showGuardIcon = options.ShowGuardIcon;
            _medal = new MedalBadge(medal, _showMedalLevel, _showGuardIcon);
            Children.Insert(_wealth == null ? 0 : 1, _medal);
        }

        bool admin = options.ShowRoomAdmin && line.IsRoomAdmin;
        if (admin && _admin == null)
        {
            _admin = MessageBadge.RoomAdmin();
            Children.Insert(Children.Count - (_title == null ? 0 : 1), _admin);
        }
        else if (!admin && _admin != null)
        {
            Children.Remove(_admin);
            _admin = null;
        }

        ChatTitle? title = options.ShowUserTitle ? line.Title : null;
        if (_title?.Title != title)
        {
            if (_title != null)
            {
                Children.Remove(_title);
            }
            _title = title == null ? null : new TitleBadge(title);
            if (_title != null)
            {
                Children.Add(_title);
            }
        }
    }

    private Size MeasureRich(Size availableSize, ChatEmoticon? sticker = null)
    {
        if (_rich == null || _sticker?.Url != sticker?.Url || _sticker?.Label != sticker?.Label)
        {
            ClearContent();
            _rich = new MessageText { SenderOnly = sticker != null, Style = RichStyle };
            _rich.SetBinding(MessageText.TranslationProperty, new Binding(nameof(ChatLine.Translation)));
            Children.Add(_rich);
            if (sticker != null)
            {
                _sticker = new EmoticonImage
                {
                    Label = sticker.Label,
                    Url = sticker.Url,
                    Width = MessageMetrics.StickerSide,
                    Height = MessageMetrics.StickerSide
                };
                _sticker.EnablePreview();
                AutomationProperties.SetName(_sticker, sticker.Label);
                Children.Add(_sticker);
            }
        }

        _width = availableSize.Width;
        _dirty = false;
        if (_sticker == null)
        {
            _rich.Measure(availableSize);
            return _rich.DesiredSize;
        }

        _sticker.Measure(availableSize);
        Size image = _sticker.DesiredSize;
        if (_rich.Inlines.Count == 0)
        {
            return image;
        }

        double reserved = image.Width + MessageMetrics.StickerGap;
        _rich.Measure(new Size(Math.Max(0, availableSize.Width - reserved), availableSize.Height));
        return new Size(_rich.DesiredSize.Width + reserved, Math.Max(_rich.DesiredSize.Height, image.Height));
    }

    private void ClearContent()
    {
        Children.Clear();
        _drawing = null;
        _rich = null;
        _sticker = null;
        _senderTop = 0;
        _wealth = null;
        _medal = null;
        _admin = null;
        _title = null;
        _dirty = true;
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        if (_rich != null && _sticker != null)
        {
            Size sender = _rich.Inlines.Count == 0 ? default : _rich.DesiredSize;
            Size image = _sticker.DesiredSize;
            _senderTop = (finalSize.Height - sender.Height) / 2;
            double x = sender.Width > 0 ? sender.Width + MessageMetrics.StickerGap : 0;
            _rich.Arrange(new Rect(new Point(0, _senderTop), sender));
            _sticker.Arrange(new Rect(new Point(x, (finalSize.Height - image.Height) / 2), image));
        }
        else if (_rich != null)
        {
            _rich.Arrange(new Rect(finalSize));
        }
        else if (_drawing != null)
        {
            double left = 0;
            foreach (UIElement badge in InternalChildren)
            {
                Size size = badge.DesiredSize;
                double top = (_drawing.FirstHeight - size.Height) / 2;
                badge.Arrange(new Rect(new Point(left, top), size));
                left += size.Width;
            }
        }
        return finalSize;
    }

    protected override void OnRender(DrawingContext context)
    {
        using DurationScope measurement = PerformanceMeter.Render();
        base.OnRender(context);
        _drawing?.Draw(context);
    }
}
