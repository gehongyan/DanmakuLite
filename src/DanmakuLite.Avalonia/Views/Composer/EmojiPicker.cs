using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using DanmakuLite.Desktop.Shell;
using DanmakuLite.ViewModels.Messages;

namespace DanmakuLite.Desktop.Views.Composer;

internal sealed class EmojiPicker
{
    private readonly ClientContext _context;
    private readonly Flyout _flyout;
    private readonly TextBlock _state = Ui.Text("", "subtle", true);
    private readonly ComboBox _categories = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly ListBox _list = new() { AutoScrollToSelectedItem = false };
    private CancellationTokenSource? _request;
    private IReadOnlyList<LiveEmoticon>? _items;
    private EmoticonPack[] _personal = [];
    private long _room;

    internal event Action<LiveEmoticon>? Selected;
    internal event Action? Expired;

    internal EmojiPicker(ClientContext context)
    {
        _context = context;
        _list.ItemTemplate = new FuncDataTemplate<EmoticonRow>((row, _) => BuildRow(row!));
        _categories.SelectionChanged += (_, _) => Filter();
        _state.Margin = new Thickness(3, 8);
        Grid body = Ui.Rows("Auto,Auto,*", _categories, _state, _list);
        body.Width = 242;
        body.Height = 265;
        _flyout = new Flyout { Content = body, Placement = PlacementMode.TopEdgeAlignedRight };
        _flyout.Closed += (_, _) => Cancel();
    }

    private Control BuildRow(EmoticonRow row)
    {
        Grid cells = new() { ColumnDefinitions = new ColumnDefinitions("*,*,*,*") };
        for (int i = 0; i < row.Items.Length; i++)
        {
            LiveEmoticon emote = row.Items[i];
            Button button = Ui.Button("", () =>
            {
                _flyout.Hide();
                Selected?.Invoke(emote);
            });
            button.HorizontalAlignment = HorizontalAlignment.Stretch;
            button.Height = 54;
            button.Padding = new Thickness(3);
            button.Content = new EmojiImage(_context.Images, emote);
            Ui.Hint(button, emote.Name);
            Grid.SetColumn(button, i);
            cells.Children.Add(button);
        }
        return row.Title == null ? cells : Ui.Stack(4, Ui.Text(row.Title, "subtle"), cells);
    }

    internal void Close()
    {
        Cancel();
        _flyout.Hide();
    }

    internal void Reset(long room)
    {
        Close();
        _room = room;
        _items = null;
        _personal = [];
        _list.ItemsSource = null;
        _categories.ItemsSource = null;
    }

    private void Cancel()
    {
        CancellationTokenSource? old = _request;
        _request = null;
        old?.Cancel();
    }

    internal async Task OpenAsync(Button source)
    {
        if (_flyout.IsOpen)
        {
            Close();
            return;
        }
        _flyout.ShowAt(source);
        if (_items != null || _request != null)
        {
            return;
        }
        _state.IsVisible = true;
        _state.Text = "正在加载表情…";
        _categories.IsVisible = false;
        using CancellationTokenSource request = CancellationTokenSource.CreateLinkedTokenSource(_context.Lifetime);
        _request = request;
        try
        {
            IReadOnlyList<LiveEmoticon> items = _context.Client is { } client
                ? await client.GetEmoticonsAsync(_room, request.Token)
                : new[] { new LiveEmoticon("演示", "[鼓掌]", "demo", null) };
            if (_request != request)
            {
                return;
            }
            _items = items;
            _personal = EmoticonPack.From(items);
            _categories.ItemsSource = new[] { "全部", "通用", "房间专属", "充电" }
                .Concat(_personal.Select(pack => pack.Title)).ToArray();
            _categories.IsVisible = items.Count > 0;
            _categories.SelectedIndex = 0;
            Filter();
        }
        catch (Exception error)
        {
            if (_request == request)
            {
                _state.Text = Feedback.Describe(error);
                if (Feedback.NeedsLogin(error))
                {
                    Close();
                    Expired?.Invoke();
                }
            }
        }
        finally
        {
            if (_request == request)
            {
                _request = null;
            }
        }
    }

    private void Filter()
    {
        if (_items == null || _categories.SelectedIndex < 0)
        {
            return;
        }
        int index = _categories.SelectedIndex;
        IEnumerable<LiveEmoticon> items = index switch
        {
            0 => _items,
            1 => _items.Where(item => item.Category == EmoticonCategory.General),
            2 => _items.Where(item => item.Category == EmoticonCategory.Room),
            3 => _items.Where(item => item.Category == EmoticonCategory.Charge),
            _ => _personal[index - 4].Items
        };
        EmoticonRow[] rows = EmoticonRow.From(items, index < 4).ToArray();
        _list.ItemsSource = rows;
        _state.Text = "暂无可用表情";
        _state.IsVisible = rows.Length == 0;
        if (rows.Length > 0)
        {
            _list.ScrollIntoView(0);
        }
    }
}
