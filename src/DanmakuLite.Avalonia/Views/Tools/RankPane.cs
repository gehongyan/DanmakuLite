using Avalonia.Automation;
using Avalonia.Controls.Templates;
using DanmakuLite.Desktop.Shell;
using DanmakuLite.ViewModels.Rankings;

namespace DanmakuLite.Desktop.Views.Tools;

internal sealed class RankPane : UserControl
{
    private static readonly RoomRankKind[] Periods =
        [RoomRankKind.GuardWeekly, RoomRankKind.GuardMonthly, RoomRankKind.GuardAccompany];

    private readonly RankListViewModel _model;
    private readonly TextBlock _summary = Ui.Text("", "subtle");
    private readonly TextBlock _status = Ui.Text("", "subtle");
    private readonly TextBlock _hint = Ui.Text("", "subtle", true);
    private readonly ListBox _entries;
    private readonly Button _refresh;
    private readonly Button _more;
    private readonly SegmentPicker? _periods;

    static RankPane()
    {
        PaddingProperty.OverrideDefaultValue<RankPane>(new Thickness(10, 2, 6, 3));
    }

    internal RankPane(RankListViewModel model, DesktopActions desktop)
    {
        _model = model;
        _refresh = Ui.Icon("\uE72C", "刷新榜单", () => _ = model.RefreshAsync());
        _refresh.Content = Ui.Glyph("\uE72C", 13);
        _refresh.Width = _refresh.Height = 26;
        _refresh.MinHeight = 0;
        ToolTip.SetTip(_refresh, "刷新榜单（间隔 5 秒）");
        _more = Ui.Button("更多", () => _ = model.LoadMoreAsync(), "link");
        Ui.Hint(_more, "加载下一页");
        _more.Padding = new Thickness(3, 0);
        _more.FontSize = 12;
        _more.MinHeight = 0;
        _entries = new ListBox
        {
            ItemTemplate = new FuncDataTemplate<RankEntry>((_, _) => new RankItem(desktop), supportsRecycling: true),
            AutoScrollToSelectedItem = false,
            Focusable = false
        };
        _entries.AddHandler(ScrollViewer.ScrollChangedEvent, RowsScrolled);
        AutomationProperties.SetName(_entries, model.IsAudience ? "房间观众贡献榜" : "大航海成员");

        TextBlock metric = Ui.Text("贡献值", "subtle");
        metric.Margin = new Thickness(3, 0, 4, 0);
        metric.IsVisible = model.IsAudience;
        if (!model.IsAudience)
        {
            _periods = new SegmentPicker(["周榜", "月榜", "陪伴榜"], Array.IndexOf(Periods, model.Kind),
                i => _ = model.SelectAsync(Periods[i]), height: 24, size: 12, columns: "32,32,44")
            {
                Margin = new Thickness(0, 0, 6, 0),
                Padding = default,
                Background = Brushes.Transparent,
                VerticalAlignment = VerticalAlignment.Center
            };
            AutomationProperties.SetName(_periods, "大航海榜单");
        }

        Grid bar = Ui.Row("Auto,*,Auto,Auto,Auto",
            (Control?)_periods ?? new Border(), _summary, metric, _more, _refresh);
        bar.Height = 28;
        _status.Classes.Add("warning");
        _hint.HorizontalAlignment = HorizontalAlignment.Center;
        _hint.IsHitTestVisible = false;
        Content = Ui.Rows("Auto,Auto,*", bar, _status, new Panel { Children = { _entries, _hint } });
        AttachedToVisualTree += (_, _) =>
        {
            _model.Changed += Update;
            Update();
        };
        DetachedFromVisualTree += (_, _) => _model.Changed -= Update;
    }

    private void RowsScrolled(object? sender, ScrollChangedEventArgs e)
    {
        // 只在主动向下滚动接近底部时翻页，窗口变高、追加数据和初次展示都不连带拉取。
        if (e.OffsetDelta.Y > 0 && e.ExtentDelta.Y == 0 && e.ViewportDelta.Y == 0
            && e.Source is ScrollViewer scroll && scroll.Extent.Height - scroll.Viewport.Height - scroll.Offset.Y < 24)
        {
            _ = _model.LoadMoreAsync();
        }
    }

    private void Update()
    {
        if (_periods != null)
        {
            int index = Array.IndexOf(Periods, _model.Kind);
            if (index != _periods.SelectedIndex)
            {
                _periods.SetSelection(index);
            }
            _periods.IsEnabled = _model.CanFetch;
        }

        IReadOnlyList<RankEntry>? items = _model.Items;
        if (!ReferenceEquals(_entries.ItemsSource, items))
        {
            _entries.ItemsSource = items;
        }
        int count = items?.Count ?? 0;
        string number = _model.Total is long total ? $"{count} / {total}" : $"{count}";
        string title = _model.Total == null && count > 0 ? "实时摘要" : "房间观众";
        _summary.Text = _model.IsAudience ? $"{title}  {number}" : number;
        ToolTip.SetTip(_summary, _model.Total is { } n ? $"已列出 {count} 人，平台统计 {n} 人" : $"已列出 {count} 人");
        _more.IsVisible = _model.CanLoadMore;
        _more.IsEnabled = !_model.IsLoading;
        _hint.IsVisible = count == 0;
        _hint.Text = _model.Hint;
        _status.IsVisible = count > 0 && !string.IsNullOrEmpty(_model.Error);
        _status.Text = _model.Error;
        ToolTip.SetTip(_status, _status.Text);
        _refresh.IsEnabled = _model.CanFetch && !_model.IsLoading;
    }
}
