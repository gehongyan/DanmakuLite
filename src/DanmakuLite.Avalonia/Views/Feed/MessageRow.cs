using System.ComponentModel;
using Avalonia.Automation;
using DanmakuLite.Desktop.Controls.Virtualization;
using DanmakuLite.Desktop.Rendering;

using DanmakuLite.Services.Diagnostics;

namespace DanmakuLite.Desktop.Views.Feed;

// 正文只有一个绘制面。需要交互的记录才创建标准按钮，保留键盘操作和辅助功能。
internal sealed class MessageRow : ListBoxItem, IRecyclableRow
{
    private readonly ReadInset _inset;
    private readonly Action _repaint;
    private RowActions? _actions;
    private readonly RowHost _host;
    private ChatLine? _line;
    private MessageDocument? _document;
    private Button? _read;
    private Button? _pin;
    private double _bodyHeight;
    private bool _attached;
    private bool _hover;
    private bool _menuOpen;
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
        _repaint = InvalidateVisual;
        _inset = new ReadInset(this, _ =>
        {
            InvalidateMeasure();
            InvalidateVisual();
        });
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
            _attached = _hover = false;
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
    internal double BodyLeft => _inset.Left;
    internal Point BodyOrigin => new(BodyLeft, Math.Round((Bounds.Height - _bodyHeight) / 2));

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (e.Pointer.Type == PointerType.Touch || _menuOpen || _document == null)
        {
            return;
        }
        PointerPoint pointer = e.GetCurrentPoint(this);
        if (_actions?.IsPointerOver == true || pointer.Properties.IsLeftButtonPressed
            || pointer.Properties.IsRightButtonPressed)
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
            _actions?.Hover(value);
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
        _line = line;
        _actions?.Reset(line != null && _hover);
        if (_line == null)
        {
            _inset.Update(null, animate: false);
            _hover = false;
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
            _inset.Update(_line, animate: false);
            ChatViewModel display = _host.Font.Display;
            bool names = display.ShowNickname;
            string description = names ? $"{_line.Nickname} {_line.Text}" : _line.TextWithoutNames;
            if (display.ShowUserTitle && _line.Title is { } title)
            {
                description = $"{title.Name} {description}";
            }
            if (display.ShowRoomAdmin && _line.IsRoomAdmin)
            {
                description = $"房管 {description}";
            }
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
            _inset.Update(_line, _hover || IsKeyboardFocusWithin);
        }
        ShowActions();
        InvalidateVisual();
    }

    private RowActions Actions
    {
        get
        {
            if (_actions == null)
            {
                _actions = new RowActions();
                LogicalChildren.Add(_actions);
                VisualChildren.Add(_actions);
                _actions.Reset(_hover);
            }
            return _actions;
        }
    }

    private void ShowActions()
    {
        if (_line == null)
        {
            return;
        }
        if (_actions != null)
        {
            _actions.IsVisible = Manual || Pins;
        }
        if (Manual && _read == null)
        {
            _read = Ui.Button("已读", () =>
            {
                if (Manual && _line != null)
                {
                    _host.Read(_line);
                }
            });
            _read.Classes.Add("ack");
            _read.Classes.Add("receipt");
            _read.Width = 52;
            _read.Height = 32;
            _read.Padding = new Thickness(0);
            Actions.Buttons.Children.Insert(0, _read);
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
            _read.IsVisible = Manual;
        }
        if (Pins && _pin == null)
        {
            _pin = RowActions.PinButton(() =>
            {
                if (Pins && _line != null)
                {
                    _host.Pin(_line);
                }
            });
            ToolTip.SetShowDelay(_pin, 450);
            Actions.Buttons.Children.Add(_pin);
        }
        if (_pin != null)
        {
            _pin.IsVisible = Pins;
            _pin.Width = Manual ? 30 : 28;
            _pin.Height = Manual ? 32 : 26;
            if (Pins && _pinned != _line.IsPinned)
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

        _document ??= _host.Layouts.Take(_line, _repaint)
            ?? new MessageDocument(_line, _host.Font, _host.Images, _repaint, this);
        double width = availableSize.Width;
        _bodyHeight = _document.Measure(Math.Max(1, width - BodyLeft));
        _actions?.Measure(availableSize);
        double height = Manual ? Math.Max(_bodyHeight, 40) + 2 : Math.Max(_bodyHeight, Pins ? 26 : 0);
        return new Size(width, height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        _actions?.Arrange(new Rect(finalSize));
        return finalSize;
    }

    public override void Render(DrawingContext context)
    {
        using DurationScope measurement = PerformanceMeter.Render();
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
        Rect bounds = new(0, 1, Bounds.Width, Math.Max(0, Bounds.Height - 2));
        if (Manual && !_line.IsMarkedRead)
        {
            context.DrawRectangle(colors.PendingPanel, null, bounds, 7, 7);
            context.DrawRectangle(colors.Gold, null, new Rect(0, 5, 3, Math.Max(0, Bounds.Height - 10)), 1.5, 1.5);
        }
        _document.Draw(context, BodyOrigin, GetValue(ForegroundContrast.OutlineProperty));
    }
}
