using DanmakuLite.Models.Settings;
using DanmakuLite.Themes;
using System.Windows.Automation;
using System.Windows.Controls.Primitives;
using DanmakuLite.Models;

namespace DanmakuLite.Views.Toolbar;

internal partial class ToolbarSettingsView
{
    private AppSettings? _settings;
    private bool _narrow;
    private int _dragFrom = -1;
    private int _dragTo = -1;
    private double _grabY;

    internal event Action? Changed;

    public ToolbarSettingsView() => InitializeComponent();

    internal void Open(AppSettings settings)
    {
        _settings = settings;
        ResetShortcuts.Content = $"恢复{settings.CurrentPreset}默认顺序和显示方式";
        RenderRows();
    }

    private void RowsSizeChanged(object sender, SizeChangedEventArgs e)
    {
        bool narrow = e.NewSize.Width < 300;
        if (!e.WidthChanged || e.NewSize.Width <= 0 || _narrow == narrow) return;
        _narrow = narrow;
        RenderRows();
    }

    private void RenderRows()
    {
        if (_settings == null) return;
        _dragFrom = _dragTo = -1;
        ShortcutRows.Children.Clear();
        var items = _settings.Toolbar;
        for (int i = 0; i < items.Length; i++) ShortcutRows.Children.Add(CreateRow(items[i], i, items.Length));
        RefreshSummary();
    }

    private void RefreshSummary()
    {
        if (_settings == null) return;
        var items = _settings.Toolbar;
        int visible = items.Count(i => i.Visibility == ToolbarVisibility.Visible);
        int hover = items.Count(i => i.Visibility == ToolbarVisibility.OnHover);
        ShortcutsToggle.Tag = $"显示 {visible} · 悬停 {hover}";
        ResetShortcuts.IsEnabled = !items.SequenceEqual(_settings.DefaultToolbar);
    }

    private Grid CreateRow(ToolbarItem item, int index, int count)
    {
        var row = new Grid { Tag = item.Action };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(20) });
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(25) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(25) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(_narrow ? 0 : 114) });
        row.RowDefinitions.Add(new RowDefinition { Height = new GridLength(34) });
        if (_narrow) row.RowDefinitions.Add(new RowDefinition { Height = new GridLength(34) });

        var grip = new Thumb { Style = Resources.Require<Style>("Grip"), ToolTip = "拖动调整顺序", Focusable = true };
        AutomationProperties.SetName(grip, $"拖动{item.Label}");
        grip.DragStarted += (_, e) => { _dragFrom = _dragTo = index; _grabY = e.VerticalOffset; };
        grip.DragDelta += DragOverRow;
        grip.DragCompleted += FinishDrag;
        grip.PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) grip.CancelDrag(); };
        row.Children.Add(grip);

        var name = new StackPanel
        {
            Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false
        };
        var icon = new TextBlock
        {
            Text = ShortcutBar.Glyph(item.Action), FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
            FontSize = 14, Width = 22, VerticalAlignment = VerticalAlignment.Center
        };
        icon.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
        name.Children.Add(icon);
        name.Children.Add(new TextBlock { Text = item.Label, VerticalAlignment = VerticalAlignment.Center });
        Grid.SetColumn(name, 1);
        row.Children.Add(name);

        void AddArrow(int direction, string icon, string label)
        {
            var button = new Button
            {
                Content = icon, ToolTip = label, Style = Resources.Require<Style>("MoveButton"),
                IsEnabled = index + direction >= 0 && index + direction < count
            };
            AutomationProperties.SetName(button, label + item.Label);
            button.Click += (_, _) => Move(index, index + direction);
            Grid.SetColumn(button, direction < 0 ? 2 : 3);
            row.Children.Add(button);
        }
        AddArrow(-1, "\uE70E", "上移");
        AddArrow(1, "\uE70D", "下移");

        var choices = new UniformGrid { Columns = 3 };
        void AddChoice(ToolbarVisibility mode, string label)
        {
            var option = new RadioButton { Content = label, Tag = mode, IsChecked = item.Visibility == mode };
            option.SetResourceReference(StyleProperty, "SegmentChoice");
            AutomationProperties.SetName(option, $"{item.Label} · {label}");
            option.Click += (_, _) => SetVisibility(index, mode);
            choices.Children.Add(option);
        }
        AddChoice(ToolbarVisibility.Visible, "显示");
        AddChoice(ToolbarVisibility.OnHover, "悬停");
        AddChoice(ToolbarVisibility.Overflow, "收纳");
        var modes = new Border
        {
            Child = choices, CornerRadius = new CornerRadius(8), Padding = new Thickness(2),
            VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(_narrow ? 0 : 4, 0, 0, 0)
        };
        modes.SetResourceReference(Border.BackgroundProperty, "Input");
        Grid.SetColumn(modes, _narrow ? 0 : 4);
        Grid.SetColumnSpan(modes, _narrow ? 4 : 1);
        Grid.SetRow(modes, _narrow ? 1 : 0);
        row.Children.Add(modes);
        return row;
    }

    private void SetVisibility(int index, ToolbarVisibility visibility)
    {
        if (_settings == null || _settings.Toolbar[index].Visibility == visibility) return;
        ToolbarItem[] items = [.. _settings.Toolbar];
        items[index] = items[index] with { Visibility = visibility };
        _settings.Toolbar = items;
        RefreshSummary();
        Changed?.Invoke();
    }

    private void DragOverRow(object sender, DragDeltaEventArgs e)
    {
        if (_dragFrom < 0 || sender is not Thumb grip || grip.Parent is not Grid { ActualHeight: > 0 } row) return;
        double y = grip.TranslatePoint(new Point(0, _grabY + e.VerticalChange), ShortcutRows).Y;
        int target = Math.Clamp((int)Math.Floor(y / row.ActualHeight), 0, ShortcutRows.Children.Count - 1);
        if (target == _dragTo) return;
        ClearDropHint();
        _dragTo = target;
        if (_dragTo == _dragFrom) return;
        var destination = (Grid)ShortcutRows.Children[_dragTo];
        destination.SetResourceReference(Panel.BackgroundProperty, "AccentPanel");
        destination.BringIntoView();
    }

    private void ClearDropHint()
    {
        if (_dragTo >= 0) ShortcutRows.Children[_dragTo].ClearValue(Panel.BackgroundProperty);
    }

    private void FinishDrag(object sender, DragCompletedEventArgs e)
    {
        ClearDropHint();
        int from = _dragFrom, to = _dragTo;
        _dragFrom = _dragTo = -1;
        if (!e.Canceled) Move(from, to);
    }

    private void Move(int from, int to)
    {
        if (_settings == null || from < 0 || from == to || to < 0 || to >= _settings.Toolbar.Length) return;
        var items = _settings.Toolbar.ToList();
        var item = items[from];
        items.RemoveAt(from);
        items.Insert(to, item);
        _settings.Toolbar = [.. items];
        RenderRows();
        ((Grid)ShortcutRows.Children[to]).BringIntoView();
        Changed?.Invoke();
    }

    private void ResetClick(object sender, RoutedEventArgs e)
    {
        if (_settings == null || !ResetShortcuts.IsEnabled) return;
        _settings.Toolbar = [.. _settings.DefaultToolbar];
        RenderRows();
        Changed?.Invoke();
    }
}
