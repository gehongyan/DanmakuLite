using System.Collections.ObjectModel;
using Avalonia.Controls.Templates;

namespace DanmakuLite.Desktop.Views.Feed;

/// <summary>收起时只显示最新一条。展开后按差异更新，保留滚动位置和已实现的行。</summary>
internal sealed class PinnedStrip : Border
{
    private readonly ObservableCollection<ChatLine> _visible = [];
    private readonly TextBlock _count = Ui.Text("", "subtle");
    private readonly TextBlock _expand = Ui.Text("", "mint");
    private readonly Button _header;
    private readonly ListBox _list;
    private ChatLine[] _pins = [];
    private bool _expanded;

    internal PinnedStrip(RowHost rows)
    {
        Bind(BackgroundProperty, this.GetResourceObservable("AccentPanel"));
        Bind(BorderBrushProperty, this.GetResourceObservable("AccentLine"));
        BorderThickness = new Thickness(1);
        CornerRadius = new CornerRadius(8);
        Padding = new Thickness(2, 0);
        Margin = new Thickness(4, 2);
        IsVisible = false;

        _count.FontSize = 11;
        TextBlock pin = Ui.Glyph("\uE718", 11);
        pin.Classes.Add("mint");
        pin.Margin = new Thickness(0, 0, 4, 0);
        _header = new Button
        {
            Content = Ui.Row("Auto,*,Auto", pin, _count, _expand),
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            FontSize = 11,
            Focusable = false,
            MinHeight = 0,
            Height = 24,
            Padding = new Thickness(4, 0)
        };
        _list = new ListBox
        {
            ItemsSource = _visible,
            ItemTemplate = new FuncDataTemplate<ChatLine>((_, _) => new PinnedItem(rows), supportsRecycling: true),
            AutoScrollToSelectedItem = false,
            FontSize = 12,
            MaxHeight = 180
        };
        _header.Click += (_, _) =>
        {
            if (_pins.Length > 1)
            {
                _expanded = !_expanded;
                UpdateRows();
                _list.ScrollIntoView(0);
            }
        };
        Child = Ui.Rows("Auto,Auto", _header, _list);
    }

    internal void Resize(double height) => _list.MaxHeight = Math.Clamp(Math.Floor(height * .4) - 30, 40, 180);

    internal void Update(List<ChatLine> pins)
    {
        if (pins.Count == 0 && _pins.Length == 0)
        {
            return;
        }
        pins.Sort(static (a, b) => b.Entry.PinOrder.CompareTo(a.Entry.PinOrder));
        if (_pins.SequenceEqual(pins))
        {
            return;
        }

        _pins = [.. pins];
        IsVisible = pins.Count > 0;
        _count.Text = $"已置顶 {pins.Count} 条";
        _header.IsHitTestVisible = _expand.IsVisible = pins.Count > 1;
        _expanded &= pins.Count > 1;
        UpdateRows();
    }

    private void UpdateRows()
    {
        _expand.Text = _expanded ? "收起" : "展开";
        int count = _expanded ? _pins.Length : Math.Min(1, _pins.Length);
        if (count == 0)
        {
            _visible.Clear();
            return;
        }

        // 集合保持按 PinOrder 降序。先移除取消置顶的记录，再插入新记录，避免重设 ItemsSource。
        for (int i = _visible.Count - 1; i >= 0; i--)
        {
            if (Array.IndexOf(_pins, _visible[i], 0, count) < 0)
            {
                _visible.RemoveAt(i);
            }
        }
        for (int i = 0; i < count; i++)
        {
            if (i < _visible.Count && ReferenceEquals(_visible[i], _pins[i]))
            {
                continue;
            }
            int old = _visible.IndexOf(_pins[i]);
            if (old >= 0)
            {
                _visible.Move(old, i);
            }
            else
            {
                _visible.Insert(i, _pins[i]);
            }
        }
    }
}
