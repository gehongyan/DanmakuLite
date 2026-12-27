using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using DanmakuLite.Speech;
using DanmakuLite.Themes;

namespace DanmakuLite.Views;

/// <summary>展示语音模型的下载大小、安装位置和手动安装步骤。</summary>
public partial class ModelHelpWindow
{
    private readonly SpeechModelInstallInfo _info;

    internal ModelHelpWindow(SpeechModel model)
    {
        InitializeComponent();
        Width = Math.Min(Width, SystemParameters.WorkArea.Width);
        Height = Math.Min(Height, SystemParameters.WorkArea.Height);
        _info = model.InstallInfo;
        ModelTitle.Text = model.DisplayName;
        Sizes.Text = $"首次下载{_info.DownloadSize}（{_info.DownloadBytes:N0} 字节） · 安装后{_info.InstalledSize}";
        Destination.Text = _info.Folder;
        Instructions.Text = _info.ManualInstructions;
    }

    /// <inheritdoc/>
    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        ThemePalette.ApplyFromOwner(this);
    }

    private void OpenFolderClick(object sender, RoutedEventArgs e)
    {
        try
        {
            Directory.CreateDirectory(_info.Folder);
            using Process? process = Process.Start(new ProcessStartInfo(_info.Folder) { UseShellExecute = true });
            Hint.Text = "请将文件直接放入此目录。";
        }
        catch (Exception ex)
            when (ex is Win32Exception or UnauthorizedAccessException or IOException or InvalidOperationException)
        {
            Hint.Text = "无法打开目录，请复制路径并检查写入权限。";
        }
    }

    private void CopyClick(object sender, RoutedEventArgs e)
    {
        try
        {
            Clipboard.SetText(string.Join(
                Environment.NewLine,
                ModelTitle.Text,
                Sizes.Text,
                _info.Folder,
                "",
                _info.ManualInstructions));
            Hint.Text = "已复制步骤、安装目录和下载地址。";
        }
        catch (ExternalException)
        {
            Hint.Text = "剪贴板正忙，请稍后重试。";
        }
    }
}
