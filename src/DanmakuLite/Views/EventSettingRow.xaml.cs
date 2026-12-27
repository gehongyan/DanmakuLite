using DanmakuLite.Models;
using DanmakuLite.Models.Settings;

namespace DanmakuLite.Views;

/// <summary>配置单个直播事件的订阅与已读方式。</summary>
public partial class EventSettingRow
{
    internal LiveEventKind Kind { get; }
    internal event Action<LiveEventKind, ReadMode?>? ModeSelected;

    internal EventSettingRow(LiveEventKind kind, string hint)
    {
        InitializeComponent();
        Kind = kind;
        VisibilityToggle.Tag = kind;
        VisibilityToggle.Content = LiveEventOptions.Label(kind);
        VisibilityToggle.ToolTip = hint;
    }

    internal void SetNarrow(bool narrow)
    {
        ModeColumn.Width = new GridLength(narrow ? 0 : 146);
        Grid.SetColumn(ModeChoices, narrow ? 0 : 1);
        Grid.SetRow(ModeChoices, narrow ? 1 : 0);
        ModeChoices.Margin = narrow ? new Thickness(0, 0, 0, 4) : new Thickness(8, 0, 0, 0);
    }

    internal void ShowReadMode(AppSettings settings)
    {
        ReadMode mode = settings.GetReadMode(Kind);
        Silent.IsChecked = mode == ReadMode.Silent;
        OnDisplay.IsChecked = mode == ReadMode.OnDisplay;
        Manual.IsChecked = mode == ReadMode.Manual;
        FollowPreset.Visibility = settings.EventReadModes.ContainsKey(Kind) ? Visibility.Visible : Visibility.Hidden;
        RadioButton defaultChoice = settings.DefaultReadMode(Kind) switch
        {
            ReadMode.Silent => Silent,
            ReadMode.Manual => Manual,
            _ => OnDisplay
        };
        FollowPreset.ToolTip = $"还原为{settings.CurrentPreset}模式的「{defaultChoice.Content}」";
    }

    private void ModeClick(object sender, RoutedEventArgs e)
    {
        ReadMode? mode = ReferenceEquals(e.OriginalSource, FollowPreset) ? null
            : ReferenceEquals(e.OriginalSource, Silent) ? ReadMode.Silent
            : ReferenceEquals(e.OriginalSource, Manual) ? ReadMode.Manual : ReadMode.OnDisplay;
        ModeSelected?.Invoke(Kind, mode);
    }
}
