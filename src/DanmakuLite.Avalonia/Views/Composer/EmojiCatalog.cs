using Avalonia.Controls.Templates;
using DanmakuLite.Desktop.Controls.Images;
using DanmakuLite.ViewModels.Messages;

namespace DanmakuLite.Desktop.Views.Composer;

/// <summary>一个包或一行四张表情对应一个虚拟化容器。搜索期间固定结果高度，保持输入框位置。</summary>
internal sealed class EmojiCatalog : UserControl
{
    private const int ResultsHeight = 211;
    private readonly ImageCache _images;
    private readonly SegmentPicker _categories;
    private readonly Button _refresh;
    private readonly TextBox _query = new() { Classes = { "bare" }, FontSize = 12 };
    private readonly Button _clear;
    private readonly Border _search;
    private readonly Grid _packHeader;
    private readonly TextBlock _title = Ui.Text("");
    private readonly TextBlock _count = Ui.Text("", "subtle");
    private readonly TextBlock _state = Ui.Text("", "subtle", true);
    private readonly ListBox _packs = new() { AutoScrollToSelectedItem = false, MaxHeight = ResultsHeight };
    private readonly ListBox _rows = new() { AutoScrollToSelectedItem = false, MaxHeight = ResultsHeight };
    private readonly Panel _results;
    private EmoticonPack[] _personal = [];
    private IReadOnlyList<LiveEmoticon> _items = [];
    private long? _packId;

    internal event Action? Reload;
    internal event Action<LiveEmoticon>? Selected;

    static EmojiCatalog() => WidthProperty.OverrideDefaultValue<EmojiCatalog>(252);

    internal EmojiCatalog(ImageCache images)
    {
        _images = images;
        _refresh = Ui.Icon("\uE72C", "重新加载表情", () => Reload?.Invoke());
        _categories = new SegmentPicker(["通用", "房间专属", "充电", "装扮收藏集"], 0, _ => ChangeCategory(),
            size: 12, columns: "*,1.6*,Auto,2*")
        { Margin = new Thickness(0, 0, 5, 0) };
        _categories[2].Width = 36;
        Grid header = Ui.Row("*,Auto", _categories, _refresh);
        header.Margin = new Thickness(0, 0, 0, 4);
        _clear = Ui.Icon("\uE711", "清除搜索", () =>
        {
            _query.Clear();
            _query.Focus();
        });
        _clear.Content = Ui.Glyph("\uE711", 11);
        _clear.Width = _clear.Height = _clear.MinHeight = 24;
        _clear.IsVisible = false;
        _query.TextChanged += (_, _) =>
        {
            _clear.IsVisible = !string.IsNullOrEmpty(_query.Text);
            if (_search?.IsVisible == true)
            {
                ShowMatches();
            }
        };
        TextBlock magnifier = Ui.Glyph("\uE721", 12);
        magnifier.Classes.Add("subtle");
        magnifier.Margin = new Thickness(1, 0, 5, 0);
        _search = new Border
        {
            Classes = { "field" },
            Height = 30,
            Margin = new Thickness(0, 2, 0, 4),
            Child = Ui.Row("Auto,*,Auto", magnifier, _query, _clear)
        };
        _title.FontWeight = FontWeight.SemiBold;
        _count.Margin = new Thickness(6, 0, 4, 0);
        _packHeader = Ui.Row("Auto,*,Auto", Ui.Icon("\uE72B", "返回表情包", ChangeCategory), _title, _count);
        _state.Margin = new Thickness(6, 12, 6, 16);
        _state.FontSize = 13;
        _state.TextAlignment = TextAlignment.Center;
        // 切换分类或搜索时，正在回收的容器会先把内容清空。
        _packs.ItemTemplate = new FuncDataTemplate<EmoticonPack>((pack, _) => pack == null ? null : PackButton(pack));
        _rows.ItemTemplate = new FuncDataTemplate<EmoticonRow>((row, _) => row == null ? null : BuildRow(row));
        _results = new Panel { Children = { _state, _packs, _rows } };
        Content = Ui.Rows("Auto,Auto,Auto,Auto", header, _search, _packHeader, _results);
        Reset();
    }

    internal void Reset(bool forgetSelection = true)
    {
        if (forgetSelection)
        {
            _packId = null;
            _categories.SetSelection(0);
        }
        _categories[2].IsVisible = false;
        _query.Clear();
        _items = [];
        _personal = [];
        _packs.ItemsSource = null;
        _rows.ItemsSource = null;
        ShowStatus("正在加载表情…", loading: true);
    }

    internal void ShowStatus(string text, bool loading = false)
    {
        _categories.IsEnabled = _refresh.IsEnabled = !loading;
        _results.Height = double.NaN;
        _search.IsVisible = _packHeader.IsVisible = _rows.IsVisible = _packs.IsVisible = false;
        _state.Text = text;
        _state.IsVisible = true;
    }

    internal void ShowItems(IReadOnlyList<LiveEmoticon> items)
    {
        _items = items;
        _personal = EmoticonPack.From(items);
        _categories.IsEnabled = _refresh.IsEnabled = true;
        _categories[2].IsVisible = items.Any(i => i.Category == EmoticonCategory.Charge);
        _query.PlaceholderText = $"搜索 {_personal.Length} 个表情包或表情";
        if (items.Count == 0)
        {
            ShowStatus("当前账号在此房间暂无可用表情");
            return;
        }

        if (!items.Any(item => Index(item) == _categories.SelectedIndex))
        {
            _categories.SetSelection(items.Min(Index));
        }
        Filter();

        static int Index(LiveEmoticon item) => item.Category switch
        {
            EmoticonCategory.Room => 1,
            EmoticonCategory.Charge => 2,
            EmoticonCategory.Personal => 3,
            _ => 0
        };
    }

    private void ChangeCategory()
    {
        _packId = null;
        _query.Clear();
        Filter();
    }

    private void Filter()
    {
        bool personal = _categories.SelectedIndex == 3 && _personal.Length > 0;
        _results.Height = personal ? ResultsHeight : double.NaN;
        _state.IsVisible = _search.IsVisible = _packHeader.IsVisible = _rows.IsVisible = _packs.IsVisible = false;
        switch (_categories.SelectedIndex)
        {
            case 0:
                ShowCategory(EmoticonCategory.General, "暂无可用的通用表情");
                break;
            case 1:
                ShowCategory(EmoticonCategory.Room, "此房间暂无可用的专属表情");
                break;
            case 2:
                ShowCategory(EmoticonCategory.Charge, "此房间暂无可用的充电表情");
                break;
            case 3 when !personal:
                ShowStatus("此房间暂无可用的装扮或收藏集表情");
                break;
            case 3 when _personal.FirstOrDefault(pack => pack.Id == _packId) is { } current:
                _packHeader.IsVisible = true;
                _title.Text = current.Title;
                _count.Text = $"{current.Items.Length} 个";
                ShowRows(current.Items, "", titles: false);
                break;
            default:
                _packId = null;
                _search.IsVisible = true;
                ShowMatches();
                break;
        }
    }

    private void ShowMatches()
    {
        string keyword = _query.Text?.Trim() ?? "";
        if (keyword.Length == 0)
        {
            _packs.ItemsSource = _personal;
            _packs.IsVisible = true;
            _rows.IsVisible = _state.IsVisible = false;
            return;
        }

        ShowRows(_personal.SelectMany(pack => pack.Items).Where(item =>
            item.Package.Contains(keyword, StringComparison.OrdinalIgnoreCase)
            || item.Name.Contains(keyword, StringComparison.OrdinalIgnoreCase)), "没有匹配的表情");
    }

    private void ShowCategory(EmoticonCategory category, string empty) =>
        ShowRows(_items.Where(item => item.Category == category), empty);

    private void ShowRows(IEnumerable<LiveEmoticon> items, string empty, bool titles = true)
    {
        _packs.IsVisible = false;
        EmoticonRow[] rows = EmoticonRow.From(items, titles).ToArray();
        _rows.ItemsSource = rows;
        _rows.IsVisible = rows.Length > 0;
        _state.IsVisible = rows.Length == 0;
        _state.Text = empty;
        if (rows.Length > 0)
        {
            _rows.ScrollIntoView(0);
        }
    }

    private Button PackButton(EmoticonPack pack)
    {
        Button open = Ui.Button("", () =>
        {
            _packId = pack.Id;
            Filter();
        }, "emote");
        open.Height = 42;
        open.Padding = new Thickness(3, 0);
        open.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        Border cover = Ui.Card(new EmojiImage(_images, pack.Initial, pack.Cover) { Width = 34, Height = 34 });
        cover.Padding = default;
        cover.CornerRadius = new CornerRadius(7);
        cover.Margin = new Thickness(0, 0, 8, 0);
        TextBlock count = Ui.Text(pack.Items.Length.ToString(), "subtle");
        count.Margin = new Thickness(6, 0);
        TextBlock arrow = Ui.Glyph("\uE76C", 10);
        arrow.Classes.Add("subtle");
        open.Content = Ui.Row("Auto,*,Auto,Auto", cover, Ui.Text(pack.Title), count, arrow);
        EmojiImage.Preview(open, _images, pack.Title, pack.Cover);
        return open;
    }

    private Control BuildRow(EmoticonRow row)
    {
        Grid cells = new() { ColumnDefinitions = new ColumnDefinitions("*,*,*,*") };
        for (int i = 0; i < row.Items.Length; i++)
        {
            LiveEmoticon item = row.Items[i];
            Button button = Ui.Button("", () => Selected?.Invoke(item), "emote");
            button.Content = new EmojiImage(_images, item.Name, item.Url) { Width = 52, Height = 36 };
            EmojiImage.Preview(button, _images, item.Name, item.Url);
            Grid.SetColumn(button, i);
            cells.Children.Add(button);
        }
        if (row.Title == null)
        {
            return cells;
        }

        TextBlock title = Ui.Text(row.Title, "subtle");
        title.Margin = new Thickness(4, 4, 4, 3);
        ToolTip.SetTip(title, row.Title);
        return Ui.Stack(0, title, cells);
    }
}
