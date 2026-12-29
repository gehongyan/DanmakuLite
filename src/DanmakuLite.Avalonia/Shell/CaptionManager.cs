using Avalonia.Platform.Storage;
using DanmakuLite.Services.Captions;
using DanmakuLite.Services.Ffmpeg;
using DanmakuLite.Services.Rooms;
using DanmakuLite.Speech;

namespace DanmakuLite.Desktop.Shell;

internal sealed class CaptionManager
{
    private readonly Window _owner;
    private readonly ClientContext _context;
    private readonly SpeechSession? _engine;
    private readonly Func<RoomSession?> _room;
    private readonly Action<string> _toast;
    private CancellationTokenSource? _preparing;
    private bool _closed;

    internal SpeechController Speech { get; }
    internal string? Progress { get; private set; }
    internal bool Preparing => _preparing != null;
    internal event Action? Changed;

    internal CaptionManager(Window owner, ClientContext context, Func<RoomSession?> room, Action<string> toast)
    {
        _owner = owner;
        _context = context;
        _room = room;
        _toast = toast;
        if (context.Client is { } client)
        {
            _engine = new SpeechSession(client, context.Settings.SpeechLanguage);
            Speech = _engine.Speech;
        }
        else
        {
            Speech = new SpeechController(() => true, (_, _) => Task.CompletedTask, DemoCaptions);
        }
        Speech.Changed += OnChanged;
    }

    private static async Task DemoCaptions(long room, Action<string, bool> report, CancellationToken token)
    {
        string[] samples = ["欢迎来到今晚的听歌会。", "下一首歌，送给还在路上的你。", "谢谢大家陪我度过这个夜晚。"];
        int index = 0;
        using PeriodicTimer timer = new(TimeSpan.FromSeconds(5));
        do
        {
            report(samples[index++ % samples.Length], true);
        } while (await timer.WaitForNextTickAsync(token));
    }

    internal void ChangeLanguage(SpeechLanguage language)
    {
        if (!Speech.Installing && !Speech.Listening && !Preparing)
        {
            _context.Settings.SpeechLanguage = language;
            _engine?.UseLanguage(language);
        }
    }

    private void OnChanged()
    {
        if (!_closed)
        {
            Changed?.Invoke();
        }
    }

    internal void Toggle() => _ = ToggleAsync();

    private async Task ToggleAsync()
    {
        if (Preparing)
        {
            _preparing?.Cancel();
            return;
        }
        if (Speech.Installing)
        {
            Speech.CancelDownload();
            return;
        }
        if (Speech.Listening)
        {
            Speech.Stop();
            return;
        }

        if (!Speech.Installed && _engine != null)
        {
            if (await Sheet.Ask(_owner, "下载语音模型", _engine.ModelPrompt(), "下载并安装") && !_closed)
            {
                await Speech.InstallAsync();
                if (!_closed && Speech.Installed)
                {
                    _toast("语音模型已就绪");
                }
            }
            return;
        }

        if (_room() is not { Room.IsLive: true } room)
        {
            _toast("请先进入正在直播的房间");
            return;
        }
        if (_engine != null && !await PrepareAsync(room))
        {
            return;
        }
        if (!_closed && room == _room() && room.Room.IsLive)
        {
            await Speech.ListenAsync(room.Room.RoomId);
        }
    }

    internal void Detect()
    {
        if (_preparing != null)
        {
            _preparing.Cancel();
            return;
        }
        _context.Settings.FfmpegPath = null;
        _ = PrepareAsync(null);
    }

    internal async Task ChooseAsync()
    {
        if (_context.Demo || Speech.Listening || Preparing)
        {
            return;
        }
        try
        {
            FilePickerOpenOptions options = new()
            {
                Title = "选择 ffmpeg.exe",
                AllowMultiple = false,
                FileTypeFilter = [new FilePickerFileType("FFmpeg") { Patterns = ["ffmpeg.exe"] }]
            };
            IReadOnlyList<IStorageFile> files = await _owner.StorageProvider.OpenFilePickerAsync(options);
            if (_closed || files.FirstOrDefault()?.TryGetLocalPath() is not { } file)
            {
                return;
            }
            string? valid = await Task.Run(() => FfmpegSetup.Find(file));
            if (_closed)
            {
                return;
            }
            if (valid == null)
            {
                _toast("请选择可用的本地 ffmpeg.exe");
                return;
            }
            _context.Settings.FfmpegPath = valid;
            OnChanged();
        }
        catch (Exception)
        {
            _toast("未能选择 FFmpeg，请检查文件权限");
        }
    }

    private async Task<bool> PrepareAsync(RoomSession? room)
    {
        if (_engine == null || _closed || Preparing || Speech.Listening || Speech.Installing)
        {
            return false;
        }

        using CancellationTokenSource request = _preparing =
            CancellationTokenSource.CreateLinkedTokenSource(_context.Lifetime);
        string? preferred = _context.Settings.FfmpegPath;
        bool Current() => !_closed && !request.IsCancellationRequested && preferred == _context.Settings.FfmpegPath
            && _owner.IsVisible && (room == null || room == _room() && room.Room.IsLive);
        async Task<bool> Ask(FfmpegSource source, string? failure) =>
            Current() && await Sheet.Ask(_owner, "安装 FFmpeg", FfmpegPrompt.Describe(source, failure), "安装")
            && Current();
        void Started(FfmpegSource source)
        {
            Progress = source == FfmpegSource.Portable ? "正在下载并校验 FFmpeg…" : $"正在通过 {source} 安装 FFmpeg…";
            _toast(Progress + " 再次点击可取消");
            OnChanged();
        }

        Progress = "正在检查 FFmpeg…";
        OnChanged();
        try
        {
            _engine.DecoderPath = await new FfmpegSetup()
                .EnsureWithPromptAsync(preferred, Ask, Started, request.Token);
            if (_engine.DecoderPath == null || !Current())
            {
                return false;
            }
            if (room == null)
            {
                _toast("FFmpeg 已就绪");
            }
            return true;
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested)
        {
            return false;
        }
        catch (Exception error)
        {
            if (Current())
            {
                _toast(error is InvalidOperationException ? error.Message : "FFmpeg 准备失败，请手动选择文件");
            }
            return false;
        }
        finally
        {
            _preparing = null;
            Progress = null;
            OnChanged();
        }
    }

    internal async Task ManualAsync(DesktopActions desktop)
    {
        if (_engine == null)
        {
            return;
        }
        string instructions = _engine.Model.InstallInfo.ManualInstructions;
        Button copy = Ui.Button("复制安装说明", () => desktop.Copy(instructions), "link");
        StackPanel body = Ui.Stack(10, Ui.Text(instructions, null, true), copy);
        Sheet dialog = new("手动安装语音模型", body, "完成") { Width = 530 };
        await dialog.ShowInfo(_owner);
        if (!_closed)
        {
            Speech.RefreshModel();
        }
    }

    internal void Close()
    {
        _closed = true;
        _preparing?.Cancel();
        Speech.Changed -= OnChanged;
        Speech.Stop();
        Speech.CancelDownload();
    }
}
