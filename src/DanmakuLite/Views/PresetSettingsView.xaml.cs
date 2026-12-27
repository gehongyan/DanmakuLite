using DanmakuLite.Models;
using DanmakuLite.Models.Settings;

namespace DanmakuLite.Views;

/// <summary>编辑观众模式和主播模式各自的工作台选项。</summary>
public partial class PresetSettingsView
{
    private AppSettings? _settings;

    internal event Action? Changed;

    /// <summary>创建模式选择及重置控件。</summary>
    public PresetSettingsView() => InitializeComponent();

    internal void Open(AppSettings settings)
    {
        _settings = settings;
        Viewer.IsChecked = settings.CurrentPreset == DisplayPreset.Viewer;
        Streamer.IsChecked = settings.CurrentPreset == DisplayPreset.Streamer;
        Reset.ToolTip = $"恢复{settings.CurrentPreset}模式的布局、快捷按钮、账号在线、直播事件、统计、消息显示和未读设置。";
    }

    private void SwitchClick(object sender, RoutedEventArgs e)
    {
        if (_settings == null)
        {
            return;
        }

        string target = ReferenceEquals(sender, Streamer) ? DisplayPreset.Streamer : DisplayPreset.Viewer;
        if (target == _settings.CurrentPreset)
        {
            return;
        }

        _settings.SwitchPreset(target);
        Changed?.Invoke();
    }

    private void ResetClick(object sender, RoutedEventArgs e)
    {
        if (_settings == null)
        {
            return;
        }

        _settings.ResetPreset();
        Changed?.Invoke();
    }
}
