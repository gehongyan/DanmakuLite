using System.ComponentModel;
using Avalonia.Automation;
using DanmakuLite.Desktop.Controls.Virtualization;
using DanmakuLite.Desktop.Rendering;

namespace DanmakuLite.Desktop.Views.Feed;

// 正文只有一个绘制面。需要交互的记录才创建标准按钮，保留键盘操作和辅助功能。
internal sealed class MessageRow : ListBoxItem, IRecyclableRow
{
    private const double ReadWidth = 61;
    private const double ReadHeight = 40;
    private const double PinWidth = 24;
    private const double PendingInset = 7;
    private readonly RowHost _host;
    private ChatLine? _line;
    private MessageDocument? _document;
    private Button? _read;
    private Button? _pin;
    private double _bodyHeight;
    private double? _animatedLeft;
    private int _readRevision;
    private bool _attached;
    private bool _below;
    private bool _hover;
    private bool _menuOpen;
    private bool _keyboardRead;
    private bool? _marked;
    private bool? _pinned;

    static MessageRow()
    {
        ClipToBoundsProperty.OverrideDefaultValue<MessageRow>(true);
        AffectsRender<MessageRow>(ForegroundContrast.OutlineProperty);
    }

    internal MessageRow(RowHost host)
    {
        _host = host;
        Template = null;
        DataContextChanged += (_, _) => AttachLine(DataContext as ChatLine);
        AttachedToVisualTree += (_, _) =>
        {
            _attached = true;
            _host.Changed += Renew;
            AttachLine(DataContext as ChatLine);
        };
        DetachedFromVisualTree += (_, _) =>
        {
            _attached = _hover = _keyboardRead = false;
            _host.Changed -= Renew;
            AttachLine(null);
        };
        PointerEntered += (_, _) => Hover(true);
        PointerExited += (_, _) =>
        {
            _host.Preview.Leave(this);
            Hover(false);
        };
        PointerPressed += (_, _) => _host.Preview.Leave(this);
        PointerWheelChanged += (_, _) => _host.Preview.Leave(this);
        ContextRequested += (_, e) =>
        {
            if (_line is not { } line)
            {
                return;
            }
            e.Handled = true;
            if (Ui.OpenMenu(this, _host.Menu(line)) is { } menu)
            {
                _menuOpen = true;
                InvalidateVisual();
                menu.Closed += (_, _) =>
                {
                    if (ReferenceEquals(line, _line))
                    {
                        _menuOpen = false;
                        InvalidateVisual();
                    }
                };
            }
        };
    }

    // 正在操作的按钮随旧行离开视觉树，避免松开时把操作交给下一条消息。
    bool IRecyclableRow.CanRecycle => !IsKeyboardFocusWithin && !IsPointerOver && !_menuOpen
        && _read?.IsPressed != true && _pin?.IsPressed != true;

    private bool Pins => _host.Font.Display.ShowMessagePins;
    private bool Manual => _line?.CanMarkRead == true;
    internal double BodyLeft => _line is { CanMarkRead: true } line
        ? _animatedLeft ?? (line.IsMarkedRead ? 0 : PendingInset)
        : 0;
    internal Point BodyOrigin => new(BodyLeft,
        Math.Round((Bounds.Height - _bodyHeight - (_below ? ReadHeight : 0)) / 2));
    private double ActionsWidth => (Manual ? ReadWidth : 0) + (Pins ? PinWidth : 0);

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (e.Pointer.Type == PointerType.Touch || _menuOpen || _document == null)
        {
            return;
        }
        PointerPoint pointer = e.GetCurrentPoint(this);
        if (pointer.Properties.IsLeftButtonPressed || pointer.Properties.IsRightButtonPressed)
        {
            _host.Preview.Leave(this);
            return;
        }
        Point point = pointer.Position - (Vector)BodyOrigin;
        _host.Preview.Hover(this, _document.ImageAt(point));
    }

    private void Hover(bool value)
    {
        if (_hover != value)
        {
            _hover = value;
            ShowActions();
            InvalidateVisual();
        }
    }

    private void AttachLine(ChatLine? line)
    {
        if (!_attached)
        {
            line = null;
        }
        if (ReferenceEquals(_line, line))
        {
            return;
        }
        if (_line != null)
        {
            _line.PropertyChanged -= LineChanged;
        }
        _host.Preview.Leave(this);
        if (_document != null)
        {
            _host.Layouts.Return(_document);
            _document = null;
        }
        _menuOpen = false;
        _readRevision++;
        _animatedLeft = null;
        _line = line;
        if (_line == null)
        {
            _hover = _keyboardRead = false;
            ClearValue(AutomationProperties.NameProperty);
            return;
        }
        _line.PropertyChanged += LineChanged;
        Renew();
    }

    private void Renew()
    {
        _host.Preview.Leave(this);
        _document?.Dispose();
        _document = null;
        if (_line != null)
        {
            bool names = _host.Font.Display.ShowNickname;
            string description = names ? $"{_line.Nickname} {_line.Text}" : _line.TextWithoutNames;
            AutomationProperties.SetName(this, description);
        }
        ShowActions();
        InvalidateMeasure();
        InvalidateVisual();
    }

    private void LineChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ChatLine.Translation))
        {
            Renew();
            return;
        }
        if (e.PropertyName == nameof(ChatLine.IsMarkedRead))
        {
            AlignReadBody();
        }
        ShowActions();
        InvalidateVisual();
    }

    private void AlignReadBody()
    {
        int revision = ++_readRevision;
        double start = _animatedLeft ?? (_marked == true ? 0 : PendingInset);
        _animatedLeft = null;
        double target = BodyLeft;
        if (!Manual || start == target || !Motion.Enabled(this))
        {
            return;
        }
        // 只在过渡中覆盖排版起点，复用或连续切换时让旧帧失效。
        Motion.Run(this, 110, progress =>
        {
            _animatedLeft = progress < 1 ? start + (target - start) * progress : null;
            InvalidateVisual();
        }, () => revision == _readRevision);
    }

    private void ShowActions()
    {
        if (_line == null)
        {
            return;
        }
        if (Manual && _read == null)
        {
            _read = Ui.Button("已读", () =>
            {
                if (_line != null)
                {
                    _host.Read(_line);
                }
            });
            _read.Classes.Add("ack");
            _read.Classes.Add("receipt");
            _read.Width = 54;
            _read.Height = 34;
            _read.Padding = new Thickness(0);
            _read.GotFocus += (_, e) => _keyboardRead = e.NavigationMethod is
                NavigationMethod.Tab or NavigationMethod.Directional;
            _read.LostFocus += (_, _) =>
            {
                if (_keyboardRead)
                {
                    _keyboardRead = false;
                    ShowActions();
                }
            };
            LogicalChildren.Add(_read);
            VisualChildren.Add(_read);
        }
        if (_read != null)
        {
            bool marked = _line.IsMarkedRead;
            if (Manual && _marked != marked)
            {
                _marked = marked;
                _read.Classes.Set("marked", marked);
                AutomationProperties.SetName(_read, marked ? "标为未读" : "标为已读");
                ToolTip.SetTip(_read, marked ? "点击标为未读" : "标记为已读");
            }
            _read.IsVisible = Manual && (!marked || _hover || _keyboardRead);
        }
        bool showPin = Pins && (_line.IsPinned || _hover);
        if (showPin && _pin == null)
        {
            _pin = Ui.Icon("\uE718", "置顶消息", () =>
            {
                if (_line != null)
                {
                    _host.Pin(_line);
                }
            });
            _pin.Width = PinWidth;
            _pin.Content = Ui.Glyph("\uE718", 12);
            _pin.Classes.Add("pin");
            _pin.Height = _pin.MinHeight = 26;
            LogicalChildren.Add(_pin);
            VisualChildren.Add(_pin);
            // 悬停可能在该行完成布局后首次创建按钮，必须安排一轮测量来确定命中区域。
            InvalidateMeasure();
        }
        if (_pin != null)
        {
            _pin.IsVisible = showPin;
            if (showPin && _pinned != _line.IsPinned)
            {
                _pinned = _line.IsPinned;
                _pin.Classes.Set("pinned", _line.IsPinned);
                AutomationProperties.SetName(_pin, _line.IsPinned ? "取消置顶" : "置顶消息");
                ToolTip.SetTip(_pin, _line.IsPinned ? "已置顶，点击取消" : "置顶这条消息");
            }
        }
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        if (_line == null || !double.IsFinite(availableSize.Width) || availableSize.Width <= 0)
        {
            return default;
        }

        _document ??= _host.Layouts.Take(_line)
            ?? new MessageDocument(_line, _host.Font, _host.Images, InvalidateVisual);
        double width = availableSize.Width;
        _below = Manual && width - ActionsWidth < 112;
        // 竖线收起时只平移绘制起点，保留排版宽度和右侧按钮的位置。
        double body = Math.Max(1, width - (Manual ? PendingInset : 0) - (_below ? 0 : ActionsWidth));
        _bodyHeight = _document.Measure(body);
        _read?.Measure(availableSize);
        _pin?.Measure(availableSize);
        double height = _below ? _bodyHeight + ReadHeight : Math.Max(_bodyHeight, Manual ? ReadHeight : 0);
        return new Size(width, Math.Max(height + (Manual ? 2 : 0), Pins ? 26 : 0));
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        double right = finalSize.Width;
        double center = _below ? finalSize.Height - 1 - ReadHeight / 2 : finalSize.Height / 2;
        if (Pins)
        {
            right -= PinWidth;
            _pin?.Arrange(new Rect(right, center - 13, PinWidth, 26));
        }
        if (Manual)
        {
            _read?.Arrange(new Rect(right - ReadWidth + 4, center - 17, 54, 34));
        }
        return finalSize;
    }

    public override void Render(DrawingContext context)
    {
        context.DrawRectangle(Brushes.Transparent, null, new Rect(Bounds.Size));
        if (_line == null || _document == null)
        {
            return;
        }
        Palette colors = _host.Font.Colors;
        if (_hover || _menuOpen)
        {
            context.DrawRectangle(colors.MessageHover, null, new Rect(Bounds.Size));
        }
        double width = Math.Max(0, Bounds.Width - (Pins && !_below ? PinWidth : 0));
        Rect bounds = new(0, 1, width, Math.Max(0, Bounds.Height - 2));
        if (Manual && !_line.IsMarkedRead)
        {
            context.DrawRectangle(colors.PendingPanel, null, bounds, 7, 7);
            context.DrawRectangle(colors.Gold, null, new Rect(0, 5, 3, Math.Max(0, Bounds.Height - 10)), 1.5, 1.5);
        }
        _document.Draw(context, BodyOrigin, GetValue(ForegroundContrast.OutlineProperty));
    }
}
