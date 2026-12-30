using Avalonia.Automation;
using Avalonia.Controls.Templates;
using DanmakuLite.Desktop.Controls.Images;
using DanmakuLite.Presentation;
using DanmakuLite.Services.Rooms;

namespace DanmakuLite.Desktop.Views.Composer;

internal sealed class MedalPicker : UserControl
{
    private readonly MedalSelection _medals;
    private readonly ComposerPanelModel _panel;
    private readonly ChatViewModel _chat;
    private readonly ImageCache _images;
    private readonly ContentControl _current = new() { VerticalAlignment = VerticalAlignment.Center };
    private readonly ListBox _items = new() { MaxHeight = 232, AutoScrollToSelectedItem = false };
    private readonly TextBlock _empty = Ui.Text("", "subtle");
    private readonly StackPanel _catalog;
    private RoomMedals? _display;

    internal MedalPicker(MedalSelection medals, ComposerPanelModel panel, ChatViewModel chat, ImageCache images)
    {
        _medals = medals;
        _panel = panel;
        _chat = chat;
        _images = images;
        Grid.SetIsSharedSizeScope(_items, true);
        AutomationProperties.SetName(_items, "粉丝灯牌列表");
        _items.ItemsSource = medals.Visible;
        _items.ItemTemplate = new FuncDataTemplate<OwnedMedal>((item, _) => item == null ? null : Row(item));
        _items.AddHandler(ScrollViewer.ScrollChangedEvent, Scrolled);
        _empty.TextAlignment = TextAlignment.Center;
        _empty.VerticalAlignment = VerticalAlignment.Center;
        _empty.Margin = new Thickness(0, 12);
        _empty.IsHitTestVisible = false;
        Panel results = new() { Children = { _items, _empty } };
        _catalog = Ui.Stack(6, SearchField(results), results);
        Content = Ui.Stack(7, Ui.Inline(9, Ui.Text("本房展示", "subtle"), _current), _catalog);
    }

    internal void Refresh()
    {
        if (_display != _medals.Current || _current.Content == null)
        {
            _display = _medals.Current;
            _current.Content = _display?.Display is { } badge ? new ComposerBadge(badge, _chat, _images)
                : _display == null ? "暂未获取" : "未展示";
        }

        _catalog.IsVisible = _medals.Restriction == null;
        _items.IsEnabled = _medals.CanChange || _medals.LoadingMore;
        _empty.Text = _medals.EmptyHint;
        _empty.IsVisible = !string.IsNullOrEmpty(_empty.Text);
    }

    private void Scrolled(object? sender, ScrollChangedEventArgs e)
    {
        if (e.OffsetDelta.Y > 0 && e.ExtentDelta.Y == 0 && e.ViewportDelta.Y == 0
            && e.Source is ScrollViewer scroll)
        {
            _panel.Scrolled(scroll.Extent.Height - scroll.Viewport.Height - scroll.Offset.Y);
        }
    }

    private Border SearchField(Panel results)
    {
        TextBox search = new()
        {
            PlaceholderText = ComposerPanelModel.SearchHint,
            Classes = { "bare" },
            Text = _medals.Query
        };
        AutomationProperties.SetName(search, ComposerPanelModel.SearchHint);
        search.ContextMenu = DraftEditMenu.Create(search, "编辑灯牌搜索");
        Button clear = Ui.Icon("\uE711", "清空搜索", () =>
        {
            search.Clear();
            search.Focus();
        });
        clear.Content = Ui.Glyph("\uE711", 12);
        clear.Width = clear.Height = clear.MinHeight = 24;
        clear.IsVisible = !string.IsNullOrEmpty(search.Text);
        search.TextChanged += (_, _) =>
        {
            string text = search.Text ?? "";
            clear.IsVisible = text.Length != 0;
            if (text.Length == 0)
            {
                results.MinHeight = 0;
            }
            else if (_medals.Query.Length == 0)
            {
                results.MinHeight = results.Bounds.Height;
            }
            _medals.Search(text);
            if (_items.ItemCount > 0)
            {
                _items.ScrollIntoView(0);
            }
        };
        return new Border { Classes = { "field" }, Height = 32, Child = Ui.Row("*,Auto", search, clear) };
    }

    private Grid Row(OwnedMedal item)
    {
        string label = item.Worn ? "摘下" : "佩戴";
        Button button = Ui.Button(label, () => _ = _medals.ChangeAsync(item));
        button.Classes.Set("active", !item.Worn);
        button.Width = 50;
        button.VerticalAlignment = VerticalAlignment.Center;
        AutomationProperties.SetName(button, $"{label}「{item.Badge.Name}」");
        TextBlock anchor = Ui.Text(_medals.Label(item), null, true);
        anchor.Margin = new Thickness(9, 3, 6, 3);
        ComposerBadge medal = new(item.Badge, _chat, _images)
        {
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Left
        };
        Grid row = Ui.Row("Auto,*,Auto", medal, anchor, button);
        row.ColumnDefinitions[0].SharedSizeGroup = "Medal";
        row.Margin = new Thickness(2, 3, 3, 3);
        return row;
    }
}
