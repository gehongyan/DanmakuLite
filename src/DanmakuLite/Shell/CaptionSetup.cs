using DanmakuLite.Models;
using DanmakuLite.Services.Captions;
using DanmakuLite.Services.Ffmpeg;
using DanmakuLite.Services.Rooms;
using DanmakuLite.Speech;
using DanmakuLite.Views;

namespace DanmakuLite.Shell;

// 只有授权安装的页面、直播间和模型仍相符时，才从准备阶段转入监听。
internal sealed class CaptionSetup
{
    private readonly MainWindow _window;
    private readonly AppSettings _settings;
    private SpeechModel _model;
    private CancellationTokenSource? _pending;
    private string? _decoderPath;

    internal SpeechController Speech { get; }
    internal bool Preparing => _pending != null;
    internal event Action? PreparationChanged;

    internal CaptionSetup(MainWindow window, AppSettings settings, BilibiliClient client)
    {
        _window = window;
        _settings = settings;
        _model = new SpeechModel(settings.SpeechLanguage);
        Speech = new SpeechController(
            () => _model.IsInstalled,
            InstallAsync,
            (room, report, token) => client.StreamVoiceAsync(
                room, (pcm, ct) => _model.RecognizeAsync(pcm, report, ct), token, _decoderPath));

        window.Settings.SpeechRequested += SpeechRequested;
        window.Settings.FfmpegRequested += async () => await PrepareFfmpegAsync(startCaptions: false);
        window.Settings.ManualModelRequested += ShowModelHelp;
        window.Settings.LanguageChanged += language =>
        {
            _model = new SpeechModel(language);
            Speech.RefreshModel();
        };
        window.Chat.Workspace.ToggleCaptions += Toggle;
    }

    private Task InstallAsync(IProgress<int> progress, CancellationToken token)
    {
        SpeechModel model = _model;
        return Task.Run(() => model.InstallAsync(progress, token), token);
    }

    internal async void Toggle()
    {
        if (_pending != null)
        {
            _pending.Cancel();
            return;
        }
        if (_window.Session == null || !Speech.Installed)
        {
            _window.Navigate(Screen.Settings);
            _window.Settings.SpeechAction.BringIntoView();
            _window.Settings.SpeechAction.Focus();
            return;
        }
        if (Speech.Listening)
        {
            Speech.Stop();
            return;
        }
        if (!_window.Session.Room.IsLive)
        {
            _window.Toast("开播后可开启字幕");
            return;
        }
        await PrepareFfmpegAsync(startCaptions: true);
    }

    private bool ConfirmFfmpeg(FfmpegSource source, string? failure)
    {
        if (source == FfmpegSource.Portable && PortableFfmpeg.InstallDirectory == null)
        {
            throw new InvalidOperationException("没有可用的本机安装目录，请手动选择 ffmpeg.exe。");
        }

        string description = source switch
        {
            FfmpegSource.WinGet =>
                "使用 WinGet 从 winget 源为当前用户安装 Gyan.FFmpeg.Essentials？\n\n由 WinGet 管理安装目录和命令链接，不升级已有版本。",
            FfmpegSource.Chocolatey =>
                "使用 Chocolatey 从社区源安装 ffmpeg？\n\n确认后将接受软件包许可并运行社区安装脚本，由 Chocolatey 管理安装位置。浮幕不会主动请求管理员权限。",
            _ => $"从 GitHub 上的 GyanD/codexffmpeg 下载 FFmpeg {PortableFfmpeg.Version} Essentials？\n\n"
                + "约 114 MiB。校验 SHA-256 后仅提取 ffmpeg.exe，不修改 PATH。\n\n"
                + $"安装目录\n{PortableFfmpeg.InstallDirectory}"
        };
        return MessageBox.Show(_window, (failure ?? "字幕需要 FFmpeg，本机尚未检测到。") + "\n\n" + description,
            "安装 FFmpeg",
            MessageBoxButton.OKCancel,
            MessageBoxImage.Question,
            MessageBoxResult.Cancel) == MessageBoxResult.OK;
    }

    private async Task PrepareFfmpegAsync(bool startCaptions)
    {
        if (_pending != null)
        {
            _pending.Cancel();
            return;
        }
        if (Speech.Listening || Speech.Installing || _window.ClosingDown)
        {
            return;
        }

        RoomSession? session = _window.Session;
        Screen page = _window.Page;
        SpeechModel model = _model;
        string? preferred = _settings.FfmpegPath;
        bool Current() =>
            !_window.ClosingDown
                && _window.IsVisible
                && _window.Page == page
                && !Speech.Installing
                && !Speech.Listening &&
            preferred == _settings.FfmpegPath &&
            (!startCaptions
                || session == _window.Session && session?.Room.IsLive == true && _model == model && Speech.Installed);
        using CancellationTokenSource pending =
            _pending = CancellationTokenSource.CreateLinkedTokenSource(_window.Lifetime);
        _window.Settings.ShowFfmpegProgress("正在检查 FFmpeg…");
        PreparationChanged?.Invoke();
        bool installing = false;
        void Started(FfmpegSource source)
        {
            installing = true;
            string status = source == FfmpegSource.Portable ? "正在下载并校验 FFmpeg…" : $"正在通过 {source} 安装 FFmpeg…";
            _window.Settings.ShowFfmpegProgress(status);
            PreparationChanged?.Invoke();
            if (page == Screen.Chat)
            {
                _window.Toast(status + " 再点字幕可取消");
            }
        }
        try
        {
            _decoderPath = await new FfmpegSetup().EnsureAsync(preferred,
                (source, error) => Current() && ConfirmFfmpeg(source, error) && Current(), Started, pending.Token);
        }
        catch (OperationCanceledException) when (pending.IsCancellationRequested)
        {
            return;
        }
        catch (InvalidOperationException error)
        {
            if (Current())
            {
                if (_window.Page != Screen.Settings)
                {
                    _window.Navigate(Screen.Settings);
                }

                _window.Settings.ChooseFfmpeg.BringIntoView();
                _window.Toast(error.Message);
            }
            return;
        }
        finally
        {
            _pending = null;
            if (!_window.ClosingDown)
            {
                _window.Settings.ShowFfmpegProgress(null);
                PreparationChanged?.Invoke();
                if (pending.IsCancellationRequested)
                {
                    _window.Toast("已取消安装 FFmpeg");
                }
            }
        }
        if (_decoderPath == null || !Current() || pending.IsCancellationRequested)
        {
            return;
        }

        if (installing)
        {
            _window.Dismiss();
        }

        if (!startCaptions)
        {
            _window.Toast("FFmpeg 已就绪");
            return;
        }
        if (session == null)
        {
            return;
        }

        if (page == Screen.Settings)
        {
            _window.Navigate(Screen.Chat, _window.SettingsFromStrip);
        }

        await Speech.ListenAsync(session.Room.RoomId);
    }

    private void ShowModelHelp()
    {
        if (Speech.Listening || Speech.Installing)
        {
            return;
        }

        ModelHelpWindow dialog = new(_model) { Owner = _window };
        if (Speech.Error is { } failure && !Speech.StreamError)
        {
            dialog.Hint.Text = failure + " 可按上方步骤手动安装。";
        }

        dialog.ShowDialog();
        if (!_window.ClosingDown)
        {
            Speech.RefreshModel();
        }
    }

    private async void SpeechRequested()
    {
        if (_pending != null)
        {
            return;
        }

        if (Speech.Installing)
        {
            Speech.CancelDownload();
            return;
        }
        if (!Speech.Installed)
        {
            await InstallModelAsync();
            return;
        }
        if (Speech.Listening)
        {
            Speech.Stop();
            if (_window.SettingsFromStrip)
            {
                _window.Navigate(Screen.Chat, inputOnly: true);
            }

            return;
        }
        if (_window.Session?.Room.IsLive == true)
        {
            await PrepareFfmpegAsync(startCaptions: true);
        }
    }

    private async Task InstallModelAsync()
    {
        SpeechModelInstallInfo info = _model.InstallInfo;
        if (MessageBox.Show(_window,
            $"下载并安装「{_model.DisplayName}」？\n\n"
                + $"含本机识别组件，首次下载{info.DownloadSize}，安装后{info.InstalledSize}。\n"
                + $"已有的完整文件将复用。\n\n安装目录\n{info.Folder}",
            "下载语音模型", MessageBoxButton.OKCancel, MessageBoxImage.Question, MessageBoxResult.Cancel)
            != MessageBoxResult.OK || _window.ClosingDown)
        {
            return;
        }

        await Speech.InstallAsync();
        if (!_window.ClosingDown && Speech.Installed)
        {
            _window.Toast("语音模型已就绪");
        }
        else if (!_window.ClosingDown && Speech.Error != null && _window.IsVisible && _window.Page == Screen.Settings)
        {
            ShowModelHelp();
        }
        else if (!_window.ClosingDown && Speech.Error != null)
        {
            _window.Toast("语音模型下载失败，可在设置中查看手动安装步骤");
        }
    }
}
