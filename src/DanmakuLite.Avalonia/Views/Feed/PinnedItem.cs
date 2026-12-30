using System.ComponentModel;
using Avalonia.Automation;
using DanmakuLite.Desktop.Controls.Images;

namespace DanmakuLite.Desktop.Views.Feed;

internal sealed class PinnedItem : UserControl
{
    static PinnedItem()
    {
        MinHeightProperty.OverrideDefaultValue<PinnedItem>(40);
        MarginProperty.OverrideDefaultValue<PinnedItem>(new Thickness(0, 1));
    }

    private readonly RowHost _rows;
    private readonly TextBlock _heading = Ui.Text("", null, true);
    private readonly TextBlock _preview = Ui.Text("");
    private readonly TextBlock _tip = Ui.Text("", null, true);
    private readonly Border _bar = new() { CornerRadius = new CornerRadius(1.5), Margin = new Thickness(0, 2) };
    private readonly Border _gift = new() { Margin = new Thickness(0, 0, 3, 0), Width = 16, Height = 16 };
    private readonly RowActions _actions = new();
    private readonly ReadInset _inset;
    private readonly Button _read;
    private readonly Border _content;
    private ChatLine? _line;
    private string? _icon;
    private string? _animation;
    private bool _attached;
    private bool _menu;

    internal PinnedItem(RowHost rows)
    {
        _rows = rows;
        _tip.MaxWidth = 320;
        ToolTip.SetTip(this, _tip);
        _bar.Bind(Border.BackgroundProperty, _bar.GetResourceObservable("Gold"));
        _heading.FontSize = 11;
        _heading.FontWeight = FontWeight.SemiBold;
        Grid header = Ui.Row("Auto,*", _gift, _heading);
        StackPanel labels = Ui.Stack(0, header, _preview);
        labels.Margin = new Thickness(4, 0);
        _inset = new ReadInset(this, left => labels.Margin = new Thickness(4 + left, 0, 4, 0));
        labels.VerticalAlignment = VerticalAlignment.Center;

        Button unpin = RowActions.PinButton(() =>
        {
            if (_line != null)
            {
                rows.Pin(_line);
            }
        });
        Ui.Hint(unpin, "取消置顶");
        unpin.Classes.Add("pinned");
        unpin.Width = 28;
        unpin.Focusable = false;
        _read = Ui.Button("已读", () =>
        {
            if (_line?.CanMarkRead == true)
            {
                rows.Read(_line);
            }
        }, "ack");
        _read.FontSize = 12;
        _read.Width = 44;
        _read.Focusable = false;
        _read.MinHeight = unpin.MinHeight = 0;
        _read.Height = unpin.Height = 28;
        _bar.HorizontalAlignment = HorizontalAlignment.Left;
        _bar.Width = 3;
        _actions.Buttons.Children.Add(_read);
        _actions.Buttons.Children.Add(unpin);
        _content = new Border
        {
            ClipToBounds = true,
            Child = new Grid { Children = { _bar, labels, _actions } }
        };
        Content = _content;

        PointerEntered += (_, _) => UpdateInteraction();
        PointerExited += (_, _) => UpdateInteraction();
        ContextRequested += (_, e) =>
        {
            if (_line is not { } line)
            {
                return;
            }
            e.Handled = true;
            if (Ui.OpenMenu(this, rows.Menu(line)) is { } menu)
            {
                _menu = true;
                UpdateInteraction();
                menu.Closed += (_, _) =>
                {
                    if (ReferenceEquals(_line, line))
                    {
                        _menu = false;
                        UpdateInteraction();
                    }
                };
            }
        };
        DataContextChanged += (_, _) => Attach(_attached ? DataContext as ChatLine : null);
        AttachedToVisualTree += (_, _) =>
        {
            _attached = true;
            rows.Changed += Refresh;
            Attach(DataContext as ChatLine);
        };
        DetachedFromVisualTree += (_, _) =>
        {
            _attached = false;
            rows.Changed -= Refresh;
            Attach(null);
        };
    }

    private void Attach(ChatLine? line)
    {
        if (ReferenceEquals(_line, line))
        {
            return;
        }

        if (_line != null)
        {
            _line.PropertyChanged -= Changed;
        }
        _menu = false;
        _line = line;
        _actions.Reset(line != null && IsPointerOver);
        _inset.Update(line, animate: false);
        if (line != null)
        {
            line.PropertyChanged += Changed;
            Refresh();
        }
    }

    private void Changed(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ChatLine.IsMarkedRead))
        {
            _inset.Update(_line, IsPointerOver);
            UpdateRead();
        }
        else if (e.PropertyName == nameof(ChatLine.Translation))
        {
            Refresh();
        }
    }

    private void Refresh()
    {
        if (_line is not { } line)
        {
            return;
        }

        PinnedSummary summary = PinnedSummary.Create(line, _rows.Font.Display);
        _heading.Text = summary.Heading.ReplaceLineEndings(" ");
        _heading.IsVisible = summary.Heading.Length > 0;
        _heading.Foreground = line.Kind == MessageKind.SuperChat ? _rows.Font.Colors.Gold : _rows.Font.Colors.Mint;
        _preview.Text = summary.Body.ReplaceLineEndings(" ");
        bool wrap = line.Kind == MessageKind.Interaction;
        _preview.TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap;
        _preview.TextTrimming = wrap ? TextTrimming.None : TextTrimming.CharacterEllipsis;
        _tip.Text = _heading.IsVisible ? $"{summary.Heading}\n{summary.Body}" : summary.Body;
        AutomationProperties.SetName(this, _tip.Text);
        _gift.IsVisible = summary.Icon != null;
        if (_icon != summary.Icon || _animation != line.GiftAnimationUrl)
        {
            _icon = summary.Icon;
            _animation = line.GiftAnimationUrl;
            EmojiImage? image = _icon == null ? null : new EmojiImage(_rows.Images, "🎁", _icon, animation: _animation);
            if (image != null)
            {
                EmojiImage.Preview(image, _rows.Images, line.Text, _icon);
            }
            _gift.Child = image;
        }
        _inset.Update(line, animate: false);
        UpdateRead();
    }

    private void UpdateRead()
    {
        bool manual = _line?.CanMarkRead == true;
        bool marked = _line?.IsMarkedRead == true;
        _bar.Opacity = manual && !marked ? 1 : 0;
        _content.Background = manual && !marked ? _rows.Font.Colors.PendingPanel : Brushes.Transparent;
        _read.IsVisible = manual;
        _read.Classes.Set("marked", marked);
        _read.Content = marked ? "撤销" : "已读";
        Ui.Hint(_read, marked ? "撤销已读" : "标为已读");
        UpdateInteraction();
    }

    private void UpdateInteraction()
    {
        Background = IsPointerOver || _menu ? _rows.Font.Colors.MessageHover : Brushes.Transparent;
        _actions.Hover(IsPointerOver);
    }
}
