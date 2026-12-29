using Avalonia.Controls.Templates;
using DanmakuLite.Desktop.Shell;
using DanmakuLite.ViewModels.Rankings;

namespace DanmakuLite.Desktop.Views.Tools;

internal sealed class RankPane : UserControl
{
    private readonly RankListViewModel _model;
    private readonly TextBlock _count = Ui.Text("", "subtle");
    private readonly TextBlock _hint = Ui.Text("", "subtle", true);
    private readonly ListBox _entries;
    private readonly Button _refresh;
    private readonly Button _more;
    private readonly Dictionary<RoomRankKind, Button> _periods = [];

    static RankPane()
    {
        PaddingProperty.OverrideDefaultValue<RankPane>(new Thickness(9, 2, 6, 5));
    }

    internal RankPane(RankListViewModel model, DesktopActions desktop)
    {
        _model = model;
        _refresh = Ui.Icon("\uE72C", "刷新榜单", () => _ = model.RefreshAsync());
        _more = Ui.Button("加载更多", () => _ = model.LoadMoreAsync(), "link");
        _more.HorizontalAlignment = HorizontalAlignment.Center;
        _entries = new ListBox
        {
            ItemTemplate = new FuncDataTemplate<RankEntry>((_, _) => new RankItem(desktop), supportsRecycling: true),
            AutoScrollToSelectedItem = false
        };
        Control category;
        if (model.IsAudience)
        {
            category = Ui.Text("房间观众");
        }
        else
        {
            StackPanel picker = Ui.Inline(2);
            foreach ((RoomRankKind kind, string label) in new[]
            {
                (RoomRankKind.GuardWeekly, "周榜"),
                (RoomRankKind.GuardMonthly, "月榜"),
                (RoomRankKind.GuardAccompany, "陪伴")
            })
            {
                Button button = Ui.Button(label, () => _ = model.SelectAsync(kind));
                button.FontSize = 12;
                button.Padding = new Thickness(5, 2);
                _periods[kind] = button;
                picker.Children.Add(button);
            }
            category = picker;
        }
        Grid bar = Ui.Row("*,Auto,Auto", category, _count, _refresh);
        bar.ColumnSpacing = 4;
        _hint.Margin = new Thickness(4, 6);
        Content = Ui.Rows("Auto,*,Auto,Auto", bar, _entries, _hint, _more);
        AttachedToVisualTree += (_, _) =>
        {
            _model.Changed += Update;
            Update();
        };
        DetachedFromVisualTree += (_, _) => _model.Changed -= Update;
    }

    private void Update()
    {
        IReadOnlyList<RankEntry>? items = _model.Items;
        _count.Text = _model.Total is long total ? $"共 {total} 人" : $"{items?.Count ?? 0} 人";
        _entries.ItemsSource = items;
        _more.IsVisible = _model.CanLoadMore;
        _more.IsEnabled = !_model.IsLoading;
        _hint.IsVisible = items is not { Count: > 0 } || _model.Error != null || _model.IsLoading;
        _hint.Text = _model.Hint;
        _refresh.IsEnabled = _model.CanFetch && !_model.IsLoading;
        foreach ((RoomRankKind kind, Button button) in _periods)
        {
            button.Classes.Set("active", _model.Kind == kind);
        }
    }
}
