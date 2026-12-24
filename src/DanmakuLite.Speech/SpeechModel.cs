namespace DanmakuLite.Speech;

public sealed class SpeechModel
{
    private readonly SpeechFiles _files;
    private readonly string _folder;
    private volatile bool _failedVerification;

    public SpeechModel() : this(SpeechLanguage.LightweightChinese) { }

    public SpeechModel(SpeechLanguage language) : this(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DanmakuLite", "Speech"), language) { }

    public SpeechModel(string cacheDirectory) : this(cacheDirectory, SpeechLanguage.LightweightChinese) { }

    public SpeechModel(string cacheDirectory, SpeechLanguage language)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(cacheDirectory);
        if (!Enum.IsDefined(language)) throw new ArgumentOutOfRangeException(nameof(language));
        Language = language;
        _files = language == SpeechLanguage.LightweightChinese ? SpeechFiles.Zipformer : SpeechFiles.SenseVoice;
        _folder = Path.Combine(Path.GetFullPath(cacheDirectory), _files.Folder);
    }

    public SpeechLanguage Language { get; }
    public SpeechModelInstallInfo InstallInfo => new(_files, _folder);
    public string DisplayName => Language == SpeechLanguage.LightweightChinese
        ? "中文实时转写 · Zipformer 14M" : "多语种转写 · SenseVoice";
    public bool IsInstalled => !_failedVerification && _files.Installed.All(f => f.HasExpectedSize(_folder));

    public async Task InstallAsync(IProgress<int> progress, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(progress);
        ct.ThrowIfCancellationRequested();
        try
        {
            await SpeechInstaller.InstallAsync(_files, _folder, progress, ct).ConfigureAwait(false);
            _failedVerification = false;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception ex) when (ct.IsCancellationRequested)
        {
            throw new OperationCanceledException("已取消安装语音模型。", ex, ct);
        }
        catch (OperationCanceledException ex)
        {
            throw new InvalidOperationException("下载转写组件超时，请检查网络后重试。", ex);
        }
        catch (HttpRequestException ex)
        {
            throw new InvalidOperationException("无法下载转写组件，请检查 NuGet 和 Hugging Face 网络连接。", ex);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            throw new InvalidOperationException("安装转写组件失败，请检查网络、磁盘空间及目录权限。", ex);
        }
    }

    public Task RecognizeAsync(Stream pcm, Action<string, bool> report, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(pcm);
        ArgumentNullException.ThrowIfNull(report);
        return Task.Run(async () =>
        {
            try
            {
                if (!await _files.VerifyAsync(_folder, ct).ConfigureAwait(false))
                {
                    _failedVerification = true;
                    throw new InvalidOperationException("转写组件缺失或损坏，请在设置中重新安装。");
                }
                ct.ThrowIfCancellationRequested();
                await SpeechRecognizer.RunAsync(_folder, Language, pcm, report, ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception ex) when (ct.IsCancellationRequested)
            {
                throw new OperationCanceledException("已停止语音转写。", ex, ct);
            }
            catch (Exception ex) when (ex is DllNotFoundException or BadImageFormatException or EntryPointNotFoundException)
            {
                throw new InvalidOperationException("无法加载本地语音引擎，请检查 Windows x64 运行库。", ex);
            }
            catch (Exception ex) when (ex is not InvalidOperationException)
            {
                throw new InvalidOperationException("语音转写中断，请检查直播间音频后重试。", ex);
            }
        }, ct);
    }
}
