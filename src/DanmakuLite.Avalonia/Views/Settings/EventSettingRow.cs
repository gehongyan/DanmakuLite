using Avalonia.Automation;

namespace DanmakuLite.Desktop.Views.Settings;

internal sealed class EventSettingRow : Grid
{
    private static readonly string[] Modes = ["静默", "即读", "手动"];
    private readonly AppSettings _settings;
    private readonly LiveEventKind _kind;
    private readonly Action _changed;
    private readonly CheckBox _visible;
    private readonly CheckBox? _captain;
    private readonly Grid _actions;
    private readonly SegmentPicker _mode;
    private readonly Button _restore;

    internal EventSettingRow(AppSettings settings, LiveEventKind kind, Action changed)
    {
        _settings = settings;
        _kind = kind;
        _changed = changed;
        string label = LiveEventOptions.Label(kind);
        ColumnDefinitions = new ColumnDefinitions("*,146");
        RowDefinitions = new RowDefinitions("35,Auto,Auto");
        _visible = Fields.Toggle(label, settings.IsEventVisible(kind), Enable);
        _visible.Height = 35;
        _visible.FontSize = 12;
        _visible.Tag = kind;
        _mode = new SegmentPicker(Modes, (int)settings.GetReadMode(kind), index => Change((ReadMode)index), 24, 12);
        Ui.Hint(_mode[0], "正常显示，不计入未读。");
        Ui.Hint(_mode[1], "显示即已读，在「全部」和对应分类同步标为已读。");
        Ui.Hint(_mode[2], "未读时高亮，点「已读」恢复普通显示，可撤销。");
        for (int i = 0; i < Modes.Length; i++)
        {
            AutomationProperties.SetName(_mode[i], $"{label} · {Modes[i]}");
        }
        _restore = Ui.Button("还原", () => Change(null), "link");
        _restore.Padding = new Thickness(0);
        _restore.FontSize = 12;
        _actions = Ui.Row("*,30", _mode, _restore);
        _actions.ColumnSpacing = 2;
        _actions.VerticalAlignment = VerticalAlignment.Center;
        Children.AddRange([_visible, _actions]);
        if (kind == LiveEventKind.GuardEntry)
        {
            _captain = Fields.Toggle("只显示舰长进场", settings.CaptainEntriesOnly, value =>
            {
                _settings.CaptainEntriesOnly = value;
                _changed();
            });
            _captain.Margin = new Thickness(15, 0, 0, 0);
            _captain.FontSize = 12;
            ToolTip.SetTip(_captain, "只筛选大航海进场。要仅看舰长进场，请同时关闭普通进场和特殊进场。");
            SetRow(_captain, 2);
            SetColumnSpan(_captain, 2);
            Children.Add(_captain);
        }
        SetNarrow(false);
        SizeChanged += (_, e) =>
        {
            if (e.WidthChanged)
            {
                SetNarrow(e.NewSize.Width < 280);
            }
        };
        Refresh();
    }

    private void SetNarrow(bool narrow)
    {
        ColumnDefinitions[1].Width = new GridLength(narrow ? 0 : 146);
        SetColumn(_actions, narrow ? 0 : 1);
        SetRow(_actions, narrow ? 1 : 0);
        _actions.Margin = narrow ? new Thickness(0, 0, 0, 4) : new Thickness(8, 0, 0, 0);
    }

    private void Enable(bool visible)
    {
        _settings.SetEventVisible(_kind, visible);
        Refresh();
        _changed();
    }

    private void Change(ReadMode? value)
    {
        _settings.SetReadMode(_kind, value);
        Refresh();
        _changed();
    }

    private void Refresh()
    {
        bool visible = _settings.IsEventVisible(_kind);
        _actions.IsVisible = visible && LiveEventOptions.HasReadMode(_kind);
        _mode.SetSelection((int)_settings.GetReadMode(_kind));
        _restore.IsVisible = _settings.EventReadModes.ContainsKey(_kind);
        string preset = Modes[(int)_settings.DefaultReadMode(_kind)];
        Ui.Hint(_restore, $"还原为{_settings.CurrentPreset}模式的「{preset}」");
        if (_captain != null)
        {
            _captain.IsVisible = visible;
        }
    }
}
