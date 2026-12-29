using Avalonia.Controls.Primitives;

namespace DanmakuLite.Desktop.Controls;

/// <summary>共用一条底色的单选按钮组，支持按方向键切换。</summary>
internal sealed class SegmentPicker : Border
{
    private readonly Panel _grid;
    private readonly Action<int> _changed;
    private readonly Button[] _options;
    private int _selected;

    static SegmentPicker()
    {
        PaddingProperty.OverrideDefaultValue<SegmentPicker>(new Thickness(2));
        CornerRadiusProperty.OverrideDefaultValue<SegmentPicker>(new CornerRadius(8));
    }

    internal SegmentPicker(string[] labels, int selected, Action<int> changed, double height = 25, double size = 13,
        string? columns = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(selected);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(selected, labels.Length);
        _selected = selected;
        _changed = changed;
        Bind(BackgroundProperty, this.GetResourceObservable("Input"));
        _grid = columns == null ? new UniformGrid { Columns = labels.Length }
            : new Grid { ColumnDefinitions = new ColumnDefinitions(columns) };
        Child = _grid;
        _options = new Button[labels.Length];
        for (int i = 0; i < labels.Length; i++)
        {
            int index = i;
            Button option = Ui.Button(labels[i], () => Select(index), "segment");
            option.Height = height;
            option.FontSize = size;
            option.HorizontalAlignment = HorizontalAlignment.Stretch;
            option.Classes.Set("active", i == selected);
            option.IsTabStop = i == selected;
            _options[i] = option;
            if (_grid is Grid)
            {
                Grid.SetColumn(option, i);
            }
            _grid.Children.Add(option);
        }
    }

    internal Button this[int index] => _options[index];
    internal int SelectedIndex => _selected;

    internal void WrapBelow(double width, int columns)
    {
        if (_grid is UniformGrid uniform)
        {
            SizeChanged += (_, e) => uniform.Columns = e.NewSize.Width < width ? columns : _options.Length;
        }
    }

    internal void SetSelection(int index)
    {
        _options[_selected].Classes.Remove("active");
        _options[_selected].IsTabStop = false;
        _selected = index;
        _options[index].Classes.Add("active");
        _options[index].IsTabStop = true;
    }

    private void Select(int index)
    {
        if (index != _selected)
        {
            SetSelection(index);
            _changed(index);
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || e.KeyModifiers != KeyModifiers.None)
        {
            return;
        }
        int offset = e.Key switch
        {
            Key.Left or Key.Up => -1,
            Key.Right or Key.Down => 1,
            _ => 0
        };
        if (offset != 0)
        {
            e.Handled = true;
            int next = _selected;
            do
            {
                next = (next + offset + _options.Length) % _options.Length;
                if (_options[next].IsEffectivelyEnabled && _options[next].IsVisible)
                {
                    _options[next].Focus(NavigationMethod.Directional);
                    Select(next);
                    break;
                }
            } while (next != _selected);
        }
    }
}
