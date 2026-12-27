using System.Drawing;
using System.Windows.Automation;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using DanmakuLite.Models.Layout;
using DanmakuLite.Models.Settings;
using DanmakuLite.Themes;

namespace DanmakuLite.Views;

/// <summary>编辑自定义事件分组的名称与事件范围。</summary>
public partial class EventGroupWindow
{
    private readonly HashSet<string> _reserved;
    private readonly Dictionary<LiveEventKind, CheckBox> _options = [];

    internal string GroupName => NameInput.Text.Trim();
    internal LiveEventKind[] Selection =>
        _options.Where(pair => pair.Value.IsChecked == true).Select(pair => pair.Key).ToArray();
    internal bool EnableSelected => EnableEvents.IsChecked == true;
    internal bool KeepOriginal
    {
        get => KeepEvents.IsChecked == true;
        set => KeepEvents.IsChecked = value;
    }

    internal EventGroupWindow(string name, IReadOnlyCollection<LiveEventKind> selected,
        IReadOnlyCollection<string> reservedNames, Func<LiveEventKind, string?> describe)
    {
        InitializeComponent();
        NameInput.MaxLength = EventGroup.MaxNameLength;
        name = name.Trim();
        _reserved = reservedNames.Select(item => item.Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        _reserved.Remove(name);
        Title = name.Length == 0 ? "浮幕 · 新建事件分组" : "浮幕 · 编辑事件分组";
        Save.Content = name.Length == 0 ? "新建" : "保存";
        NameInput.Text = name;
        foreach (IGrouping<string, LiveEventKind> group in Enum.GetValues<LiveEventKind>()
            .Where(LiveEventOptions.HasReadMode).GroupBy(LiveEventOptions.Group))
        {
            StackPanel section = new()
            { Tag = group.Key };
            TextBlock heading = new()
            {
                Text = group.Key,
                Margin = new Thickness(5, 9, 0, 4),
                FontSize = 12,
                FontWeight = FontWeights.SemiBold
            };
            heading.SetResourceReference(TextBlock.ForegroundProperty, "Mint");
            section.Children.Add(heading);
            foreach (LiveEventKind kind in group)
            {
                string label = LiveEventOptions.Label(kind);
                string? note = describe(kind);
                CheckBox box = new()
                { Content = label, IsChecked = selected.Contains(kind), Tag = note, ToolTip = note };
                AutomationProperties.SetName(box, label);
                if (!string.IsNullOrEmpty(note))
                {
                    AutomationProperties.SetHelpText(box, note);
                }

                _options.Add(kind, box);
                section.Children.Add(box);
            }
            Sections.Children.Add(section);
        }
        Sections.AddHandler(ButtonBase.ClickEvent, new RoutedEventHandler((_, _) => UpdateState()));
        NameInput.TextChanged += (_, _) => UpdateState();
        SearchInput.TextChanged += (_, _) => Filter();
        Loaded += (_, _) =>
        {
            NameInput.Focus();
            NameInput.SelectAll();
        };
        Filter();
    }

    /// <inheritdoc/>
    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        ThemePalette.ApplyFromOwner(this);
        Window owner = Owner ?? this;
        Rectangle area = System.Windows.Forms.Screen.FromHandle(new WindowInteropHelper(owner).Handle).WorkingArea;
        DpiScale dpi = VisualTreeHelper.GetDpi(owner);
        Width = Math.Min(Width, area.Width / dpi.DpiScaleX);
        Height = Math.Min(Height, area.Height / dpi.DpiScaleY);
    }

    /// <inheritdoc/>
    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (e.Key != Key.F || Keyboard.Modifiers != ModifierKeys.Control)
        {
            return;
        }

        SearchInput.Focus();
        SearchInput.SelectAll();
        e.Handled = true;
    }

    private void ClearSearchClick(object sender, RoutedEventArgs e)
    {
        SearchInput.Clear();
        SearchInput.Focus();
    }

    private void Filter()
    {
        string query = SearchInput.Text.Trim();
        bool Matches(object value) => value is string text && text.Contains(query, StringComparison.OrdinalIgnoreCase);
        bool any = false;
        foreach (StackPanel section in Sections.Children)
        {
            bool groupMatch = Matches(section.Tag);
            bool visible = false;
            foreach (CheckBox box in section.Children.OfType<CheckBox>())
            {
                bool show = groupMatch || Matches(box.Content) || Matches(box.Tag);
                box.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
                visible |= show;
            }
            section.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
            any |= visible;
        }
        NoResults.Visibility = any ? Visibility.Collapsed : Visibility.Visible;
        ClearSearch.Visibility = SearchInput.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        SelectAll.Content = query.Length == 0 ? "全选" : "全选匹配项";
        ClearSelection.Content = query.Length == 0 ? "清空" : "清空匹配项";
        ListScroll.ScrollToTop();
        UpdateState();
    }

    private void SelectClick(object sender, RoutedEventArgs e)
    {
        foreach (CheckBox box in _options.Values)
        {
            if (box.Visibility == Visibility.Visible)
            {
                box.IsChecked = ReferenceEquals(sender, SelectAll);
            }
        }

        UpdateState();
    }

    private void UpdateState()
    {
        string name = GroupName;
        int count = _options.Values.Count(box => box.IsChecked == true);
        NameCount.Text = $"{name.Length} / {NameInput.MaxLength}";
        SelectedCount.Text = $"已选 {count} / {_options.Count}";
        SelectAll.IsEnabled = _options.Values.Any(box => box.Visibility == Visibility.Visible && box.IsChecked != true);
        ClearSelection.IsEnabled = _options.Values.Any(box =>
            box.Visibility == Visibility.Visible && box.IsChecked == true);
        Hint.Text = name.Length == 0 ? "请输入分组名称"
            : !EventGroup.IsValidName(name) ? "请输入有效的分组名称"
            : _reserved.Contains(name) ? "分组名称已存在"
            : count == 0 ? "请至少选择一项事件" : "";
        Save.IsEnabled = Hint.Text.Length == 0;
    }

    private void SaveClick(object sender, RoutedEventArgs e)
    {
        if (Save.IsEnabled)
        {
            DialogResult = true;
        }
    }
}
