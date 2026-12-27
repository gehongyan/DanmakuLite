using System.Windows.Controls.Primitives;
using DanmakuLite.Models;
using DanmakuLite.Models.Settings;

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
        if (!e.WidthChanged || e.NewSize.Width <= 0 || _narrow == narrow)
        {
            return;
        }

        _narrow = narrow;
        CancelDrag();
        foreach (ToolbarSettingRow row in ShortcutRows.Children)
        {
            row.SetNarrow(narrow);
        }
    }

    private void CancelDrag()
    {
        if (_dragFrom < 0)
        {
            return;
        }

        ToolbarSettingRow row = RowAt(_dragFrom);
        ClearDropHint();
        _dragFrom = _dragTo = -1;
        if (row.DragHandle.IsDragging)
        {
            row.DragHandle.CancelDrag();
        }
    }

    private ToolbarSettingRow RowAt(int index) => (ToolbarSettingRow)ShortcutRows.Children[index];

    private void RenderRows()
    {
        if (_settings == null)
        {
            return;
        }

        CancelDrag();
        ToolbarItem[] items = _settings.Toolbar;
        UIElementCollection rows = ShortcutRows.Children;
        if (rows.Count > items.Length)
        {
            rows.RemoveRange(items.Length, rows.Count - items.Length);
        }

        for (int i = 0; i < items.Length; i++)
        {
            if (rows.Count == i)
            {
                rows.Add(CreateRow(i));
            }

            RowAt(i).Display(items[i], canMoveUp: i > 0, canMoveDown: i + 1 < items.Length);
        }
        RefreshSummary();
    }

    private ToolbarSettingRow CreateRow(int index)
    {
        ToolbarSettingRow row = new();
        row.SetNarrow(_narrow);
        row.DragHandle.DragStarted += (_, e) =>
        {
            _dragFrom = _dragTo = index;
            _grabY = e.VerticalOffset;
        };
        row.DragHandle.DragDelta += DragOverRow;
        row.DragHandle.DragCompleted += FinishDrag;
        row.MoveUp.Click += (_, _) => Move(index, index - 1);
        row.MoveDown.Click += (_, _) => Move(index, index + 1);
        row.ModeSelected += mode => SetVisibility(index, mode);
        return row;
    }

    private void RefreshSummary()
    {
        if (_settings == null)
        {
            return;
        }

        ToolbarItem[] items = _settings.Toolbar;
        int visible = items.Count(i => i.Visibility == ToolbarVisibility.Visible);
        int hover = items.Count(i => i.Visibility == ToolbarVisibility.OnHover);
        ShortcutsToggle.Tag = $"显示 {visible} · 悬停 {hover}";
        ResetShortcuts.IsEnabled = !items.SequenceEqual(_settings.DefaultToolbar);
    }

    private void SetVisibility(int index, ToolbarVisibility visibility)
    {
        if (_settings == null || (uint)index >= (uint)_settings.Toolbar.Length)
        {
            return;
        }

        if (_settings.Toolbar[index].Visibility == visibility)
        {
            return;
        }

        ToolbarItem[] items = [.. _settings.Toolbar];
        items[index] = items[index] with { Visibility = visibility };
        _settings.Toolbar = items;
        RefreshSummary();
        Changed?.Invoke();
    }

    private void DragOverRow(object sender, DragDeltaEventArgs e)
    {
        if (_dragFrom < 0 || sender is not Thumb grip || grip.Parent is not Grid { ActualHeight: > 0 } row)
        {
            return;
        }

        double y = grip.TranslatePoint(new Point(0, _grabY + e.VerticalChange), ShortcutRows).Y;
        int target = Math.Clamp((int)Math.Floor(y / row.ActualHeight), 0, ShortcutRows.Children.Count - 1);
        if (target == _dragTo)
        {
            return;
        }

        ClearDropHint();
        _dragTo = target;
        if (_dragTo == _dragFrom)
        {
            return;
        }

        ToolbarSettingRow destination = RowAt(_dragTo);
        destination.SetResourceReference(Panel.BackgroundProperty, "AccentPanel");
        destination.BringIntoView();
    }

    private void ClearDropHint()
    {
        if (_dragTo >= 0)
        {
            ShortcutRows.Children[_dragTo].ClearValue(Panel.BackgroundProperty);
        }
    }

    private void FinishDrag(object sender, DragCompletedEventArgs e)
    {
        ClearDropHint();
        int from = _dragFrom, to = _dragTo;
        _dragFrom = _dragTo = -1;
        if (!e.Canceled)
        {
            Move(from, to);
        }
    }

    private void Move(int from, int to)
    {
        if (_settings == null || from == to)
        {
            return;
        }

        int count = _settings.Toolbar.Length;
        if ((uint)from >= (uint)count || (uint)to >= (uint)count)
        {
            return;
        }

        List<ToolbarItem> items = _settings.Toolbar.ToList();
        ToolbarItem item = items[from];
        items.RemoveAt(from);
        items.Insert(to, item);
        _settings.Toolbar = [.. items];
        RenderRows();
        RowAt(to).BringIntoView();
        Changed?.Invoke();
    }

    private void ResetClick(object sender, RoutedEventArgs e)
    {
        if (_settings == null || !ResetShortcuts.IsEnabled)
        {
            return;
        }

        _settings.Toolbar = [.. _settings.DefaultToolbar];
        RenderRows();
        Changed?.Invoke();
    }
}
