using DanmakuLite.Effects;
using DanmakuLite.Models.Settings;
using DanmakuLite.Themes;
using DanmakuLite.ViewModels.Messages;

namespace DanmakuLite.Views;

/// <summary>按表情包分组显示可用的直播表情。</summary>
public partial class EmoticonPicker
{
    private CancellationTokenSource? _loading;
    private long _room;
    private long? _lastPackId;
    private EmoticonPack[] _packs = [];
    private LiveEmoticon[] _general = [];
    private LiveEmoticon[] _exclusive = [];
    private LiveEmoticon[] _charge = [];

    internal Func<long, CancellationToken, Task<IReadOnlyList<LiveEmoticon>>>? LoadItems { get; set; }
    internal event Action<LiveEmoticon>? Selected;
    internal event Action? SessionExpired;

    /// <summary>创建直播间表情选择器。</summary>
    public EmoticonPicker() => InitializeComponent();

    internal const double MinimumForeground = 0.95;

    internal static SolidColorBrush ReadableBackground(SolidColorBrush background)
    {
        Color color = background.Color;
        if (color.A >= 217)
        {
            return background;
        }

        color.A = 217; // 85%，不改变主窗口的画刷。
        return new SolidColorBrush(color);
    }

    internal void ApplyAppearance(
        bool light,
        SolidColorBrush background,
        double foregroundOpacity,
        bool highContrast,
        ThemeColors? colors = null)
    {
        ThemePalette.Apply(this, light, colors);
        Frame.Background = ReadableBackground(background);
        TextContrastEffect.Apply(ForegroundLayer, highContrast, Math.Max(MinimumForeground, foregroundOpacity), light);
    }

    internal async Task LoadAsync(long room)
    {
        Reset();
        _room = room;
        if (LoadItems == null)
        {
            Hint.Text = "表情服务暂不可用";
            return;
        }
        Hint.Text = "正在加载表情…";
        using CancellationTokenSource request = _loading = new CancellationTokenSource();
        Refresh.IsEnabled = false;
        Categories.IsEnabled = false;
        try
        {
            IReadOnlyList<LiveEmoticon> items = await LoadItems(room, request.Token);
            if (_loading != request)
            {
                return;
            }

            if (items.Count == 0)
            {
                Hint.Text = "当前账号在此房间暂无可用表情";
                return;
            }
            _general = items.Where(item => item.Category == EmoticonCategory.General).ToArray();
            _exclusive = items.Where(item => item.Category == EmoticonCategory.Room).ToArray();
            _charge = items.Where(item => item.Category == EmoticonCategory.Charge).ToArray();
            ChargeTab.Visibility = _charge.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
            _packs = EmoticonPack.From(items);
            SearchHint.Text = $"搜索 {_packs.Length} 个表情包或表情";
            if (GeneralTab.IsChecked == true && _general.Length == 0
                || RoomTab.IsChecked == true && _exclusive.Length == 0
                || ChargeTab.IsChecked == true && _charge.Length == 0
                || PersonalTab.IsChecked == true && _packs.Length == 0)
            {
                _lastPackId = null;
                RadioButton available = _general.Length > 0 ? GeneralTab : _exclusive.Length > 0 ? RoomTab
                    : _charge.Length > 0 ? ChargeTab : PersonalTab;
                available.IsChecked = true;
            }
            ShowCategory();
        }
        catch (Exception error)
        {
            if (_loading != request)
            {
                return;
            }

            Hint.Text = Feedback.Describe(error);
            if (Feedback.NeedsLogin(error))
            {
                SessionExpired?.Invoke();
            }
        }
        finally
        {
            if (_loading == request)
            {
                _loading = null;
                Refresh.IsEnabled = true;
                Categories.IsEnabled = _general.Length + _exclusive.Length + _charge.Length + _packs.Length > 0;
            }
        }
    }

    internal void Reset()
    {
        CancellationTokenSource? previous = _loading;
        _loading = null;
        previous?.Cancel();
        _room = 0;
        _packs = [];
        _general = _exclusive = _charge = [];
        ChargeTab.Visibility = Visibility.Collapsed;
        Refresh.IsEnabled = true;
        Hint.Text = PackTitle.Text = PackCount.Text = SearchHint.Text = "";
        Search.Clear();
        SearchBox.Visibility = PackHeader.Visibility = Packages.Visibility = Visibility.Collapsed;
        Results.Height = double.NaN;
        Packages.ItemsSource = null;
        Hint.Visibility = Visibility.Visible;
        Rows.ItemsSource = null;
        Rows.Visibility = Visibility.Collapsed;
    }

    internal void ForgetSelection()
    {
        _lastPackId = null;
        GeneralTab.IsChecked = true;
    }

    private void CategoryClick(object sender, RoutedEventArgs e)
    {
        _lastPackId = null;
        if (Search.Text.Length > 0)
        {
            Search.Clear();
        }
        else
        {
            ShowCategory();
        }
    }

    private void ShowCategory()
    {
        Packages.Visibility = PackHeader.Visibility = Visibility.Collapsed;
        Hint.Visibility = Rows.Visibility = Visibility.Collapsed;
        Rows.ItemsSource = null;
        // 弹层从下向上展开，搜索时保持输入框位置和输入法焦点不变。
        bool personal = PersonalTab.IsChecked == true && _packs.Length > 0;
        Results.Height = personal ? 211 : double.NaN;
        if (!personal)
        {
            SearchBox.Visibility = Visibility.Collapsed;
        }

        if (PersonalTab.IsChecked != true)
        {
            if (RoomTab.IsChecked == true)
            {
                ShowRows(_exclusive, "此房间暂无可用的专属表情");
            }
            else if (ChargeTab.IsChecked == true)
            {
                ShowRows(_charge, "此房间暂无可用的充电表情");
            }
            else
            {
                ShowRows(_general, "暂无可用的通用表情");
            }

            return;
        }
        if (_packs.Length == 0)
        {
            Hint.Text = "此房间暂无可用的装扮或收藏集表情";
            Hint.Visibility = Visibility.Visible;
            return;
        }
        // 只记住包号，重新打开面板始终从本次权限列表获取实际表情。
        if (_lastPackId != null && _packs.FirstOrDefault(p => p.Id == _lastPackId) is { } current)
        {
            SearchBox.Visibility = Visibility.Collapsed;
            PackHeader.Visibility = Visibility.Visible;
            PackTitle.Text = current.Title;
            PackCount.Text = $"{current.Items.Length} 个";
            ShowRows(current.Items, "", showTitles: false);
            return;
        }
        _lastPackId = null;
        SearchBox.Visibility = Visibility.Visible;
        string query = Search.Text.Trim();
        if (query.Length == 0)
        {
            Packages.ItemsSource = _packs;
            Packages.Visibility = Visibility.Visible;
            return;
        }
        IEnumerable<LiveEmoticon> matches = _packs.SelectMany(p => p.Items).Where(item =>
            item.Package.Contains(query, StringComparison.OrdinalIgnoreCase)
            || item.Name.Contains(query, StringComparison.OrdinalIgnoreCase));
        ShowRows(matches, "没有匹配的表情");
    }

    private void ShowRows(IEnumerable<LiveEmoticon> items, string emptyHint, bool showTitles = true)
    {
        EmoticonRow[] rows = EmoticonRow.From(items, showTitles).ToArray();
        if (rows.Length == 0)
        {
            Hint.Text = emptyHint;
            Hint.Visibility = Visibility.Visible;
            return;
        }
        Rows.ItemsSource = rows;
        Rows.Visibility = Visibility.Visible;
        Rows.ScrollIntoView(rows[0]);
    }

    private void PackClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: EmoticonPack pack })
        {
            return;
        }

        _lastPackId = pack.Id;
        ShowCategory();
    }

    private void PackBackClick(object sender, RoutedEventArgs e)
    {
        _lastPackId = null;
        ShowCategory();
    }

    private void SearchChanged(object sender, TextChangedEventArgs e)
    {
        SearchHint.Visibility = Search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        ClearSearch.Visibility = Search.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        if (_room > 0)
        {
            ShowCategory();
        }
    }

    private void ClearSearchClick(object sender, RoutedEventArgs e)
    {
        Search.Clear();
        Search.Focus();
    }

    private async void RefreshClick(object sender, RoutedEventArgs e)
    {
        if (_room > 0 && _loading == null)
        {
            await LoadAsync(_room);
        }
    }

    private void SelectClick(object sender, RoutedEventArgs e)
    {
        if (_room > 0 && sender is Button { DataContext: LiveEmoticon item })
        {
            Selected?.Invoke(item);
        }
    }
}
