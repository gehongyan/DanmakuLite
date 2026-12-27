using DanmakuLite.Speech.Installation;
using DanmakuLite.Speech.Recognition;
namespace DanmakuLite.Speech;

/// <summary>管理一个语种的本地语音模型。构造对象不会创建目录或启动下载。</summary>
public sealed class SpeechModel
{
    private readonly SpeechFiles _files;
    private readonly string _folder;
    private volatile bool _failedVerification;

    /// <summary>使用默认缓存中的轻量中文模型。</summary>
    public SpeechModel() : this(SpeechLanguage.LightweightChinese) { }

    /// <summary>使用默认缓存中的指定语言模型。</summary>
    /// <param name="language">识别语种。</param>
    public SpeechModel(SpeechLanguage language) : this(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DanmakuLite", "Speech"), language)
    { }

    /// <summary>从指定缓存目录加载轻量中文模型。</summary>
    /// <param name="cacheDirectory">包含各模型子目录的缓存根目录。</param>
    public SpeechModel(string cacheDirectory) : this(cacheDirectory, SpeechLanguage.LightweightChinese) { }

    /// <summary>指定语种和模型缓存。多语种识别共用一套模型文件。</summary>
    /// <param name="cacheDirectory">模型缓存根目录。</param>
    /// <param name="language">识别语种。</param>
    /// <exception cref="ArgumentOutOfRangeException">不支持指定的语种。</exception>
    public SpeechModel(string cacheDirectory, SpeechLanguage language)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(cacheDirectory);
        if (!Enum.IsDefined(language))
        {
            throw new ArgumentOutOfRangeException(nameof(language));
        }

        Language = language;
        _files = language == SpeechLanguage.LightweightChinese ? SpeechFiles.Zipformer : SpeechFiles.SenseVoice;
        _folder = Path.Combine(Path.GetFullPath(cacheDirectory), _files.Folder);
    }

    /// <summary>识别时使用的语种。</summary>
    public SpeechLanguage Language { get; }
    /// <summary>该模型的缓存位置、文件大小和手动安装步骤。</summary>
    public SpeechModelInstallInfo InstallInfo => new(_files, _folder);
    /// <summary>在设置界面显示的模型名称。</summary>
    public string DisplayName => Language == SpeechLanguage.LightweightChinese
        ? "中文实时转写 · Zipformer 14M" : "多语种转写 · SenseVoice";
    /// <summary>快速检查所需文件是否存在且大小正确。识别开始前还会校验文件内容。</summary>
    public bool IsInstalled => !_failedVerification && _files.Installed.All(f => f.HasExpectedSize(_folder));

    /// <summary>下载并校验缺少的组件，保留已通过校验的模型文件。</summary>
    /// <param name="progress">按字节计算的进度百分比，安装完成后报告 100。</param>
    /// <param name="ct">取消安装的令牌。</param>
    /// <returns>安装完成时结束的任务。</returns>
    /// <exception cref="InvalidOperationException">无法下载、校验或写入模型文件。</exception>
    public async Task InstallAsync(IProgress<int> progress, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(progress);
        ct.ThrowIfCancellationRequested();
        try
        {
            await SpeechInstaller.InstallAsync(_files, _folder, progress, ct).ConfigureAwait(false);
            _failedVerification = false;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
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

    /// <summary>从调用方提供的音频流中读取 16 kHz 单声道、有符号 16 位小端 PCM。</summary>
    /// <param name="pcm">从当前位置读取的流，调用方负责关闭。</param>
    /// <param name="report">接收字幕和定稿标志，回调可能发生在工作线程。</param>
    /// <param name="ct">取消转写的令牌。</param>
    /// <returns>读至流尾并提交最后一句后结束的任务。</returns>
    /// <exception cref="InvalidOperationException">模型未就绪、加载失败或音频转写中断。</exception>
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
                SherpaRuntime.Load(_folder);
                Task recognition = Language == SpeechLanguage.LightweightChinese
                    ? ZipformerRecognizer.RunAsync(_folder, pcm, report, ct)
                    : SenseVoiceRecognizer.RunAsync(_folder, Language, pcm, report, ct);
                await recognition.ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex) when (ct.IsCancellationRequested)
            {
                throw new OperationCanceledException("已停止语音转写。", ex, ct);
            }
            catch (Exception ex)
                when (ex is DllNotFoundException or BadImageFormatException or EntryPointNotFoundException)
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
