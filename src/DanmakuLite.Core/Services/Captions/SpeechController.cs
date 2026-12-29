using System.Collections.ObjectModel;

namespace DanmakuLite.Services.Captions;

// UI 线程管理安装和收音会话。切房后，旧任务延迟到达的进度不得修改新会话。
internal sealed class SpeechController
{
    private readonly Func<bool> _installed;
    private readonly Func<IProgress<int>, CancellationToken, Task> _install;
    private readonly Func<long, Action<string, bool>, CancellationToken, Task> _listen;
    private readonly CaptionHistory _history = new();
    private readonly CaptionTranslationQueue _translations;
    private CancellationTokenSource? _download;
    private CancellationTokenSource? _stream;

    internal SpeechController(
        Func<bool> installed,
        Func<IProgress<int>, CancellationToken, Task> install,
        Func<long, Action<string, bool>, CancellationToken, Task> listen)
    {
        _installed = installed;
        _install = install;
        _listen = listen;
        Installed = installed();
        _translations = new CaptionTranslationQueue(_history);
        _translations.Changed += () => Changed?.Invoke();
    }

    public event Action? Changed;

    public bool Installed { get; private set; }
    public bool Installing => _download != null;
    public bool Listening => _stream != null;
    public int Percent { get; private set; }
    public string? Error { get; private set; }
    public bool StreamError { get; private set; }
    public string Caption => Listening && _history.Current.Length == 0 ? "正在连接语音…" : _history.Current;
    public int CaptionsBehind => _history.Behind;
    public long? CaptionNumber => Listening && Error == null ? _history.CurrentNumber : null;
    public ReadOnlyObservableCollection<CaptionLine> CaptionLines => _history.Lines;
    public string? LiveOnlyTranslation => _translations.LiveOnly;
    public string? Translation => _translations.Current;
    public string TranslationOriginal => _translations.Original ?? Caption;
    public string? TranslationError => _translations.Error;

    public void ConfigureTranslation(Func<string, CancellationToken, Task<string>>? translate, bool keepHistory = true)
    {
        _translations.Configure(translate, keepHistory);
    }

    public void ScrollCaptions(int steps)
    {
        if (!Listening || steps == 0)
        {
            return;
        }

        bool moved = false;
        while (steps != 0 && (steps > 0 ? _history.Previous() : _history.Next()))
        {
            steps -= Math.Sign(steps);
            moved = true;
        }
        if (moved)
        {
            Changed?.Invoke();
        }
    }

    public void ResumeCaptions()
    {
        if (_history.Resume())
        {
            Changed?.Invoke();
        }
    }

    public void RefreshModel()
    {
        if (Installing || Listening)
        {
            return;
        }

        Installed = _installed();
        StreamError = false;
        Error = null;
        Percent = 0;
        Changed?.Invoke();
    }

    public async Task InstallAsync()
    {
        if (Installing || Installed)
        {
            return;
        }

        using CancellationTokenSource download = _download = new CancellationTokenSource();
        Error = null;
        StreamError = false;
        Percent = 0;
        Changed?.Invoke();
        CancellationToken token = download.Token;
        Progress<int> progress = new(value =>
        {
            if (_download?.Token != token || token.IsCancellationRequested)
            {
                return;
            }

            Percent = Math.Clamp(value, 0, 100);
            Changed?.Invoke();
        });
        try
        {
            await _install(progress, token);
            Installed = true;
            Percent = 100;
        }
        catch (OperationCanceledException) when (download.IsCancellationRequested) { }
        catch (Exception ex)
        {
            Error = ex is InvalidOperationException ? ex.Message : "模型安装失败，请检查网络和可用空间后重试";
        }
        finally
        {
            _download = null;
            Changed?.Invoke();
        }
    }

    public void CancelDownload() => _download?.Cancel();

    public async Task ListenAsync(long roomId)
    {
        if (!Installed || Listening)
        {
            return;
        }

        using CancellationTokenSource stream = _stream = new CancellationTokenSource();
        Error = null;
        StreamError = false;
        _history.Clear();
        Changed?.Invoke();
        CancellationToken token = stream.Token;
        IProgress<(string Text, bool Final)> progress = new Progress<(string Text, bool Final)>(line =>
        {
            if (_stream?.Token != token || string.IsNullOrWhiteSpace(line.Text))
            {
                return;
            }

            long? id = _history.Report(line.Text, line.Final);
            if (id.HasValue)
            {
                _ = _translations.EnqueueAsync(id.Value, line.Text);
            }

            Changed?.Invoke();
        });
        try
        {
            await _listen(roomId, (text, final) => progress.Report((text, final)), token);
            if (_stream == stream)
            {
                Error = "直播间音频已结束";
            }
        }
        catch (Exception ex)
        {
            if (_stream == stream)
            {
                Error = ex is BilibiliException or InvalidOperationException ? ex.Message : "音频连接或识别中断，请重新开启字幕";
            }
        }
        finally
        {
            if (_stream == stream)
            {
                _stream = null;
                _translations.Cancel();
                StreamError = Error != null;
                Installed = _installed();
                _history.Clear();
                Changed?.Invoke();
            }
        }
    }

    public void Stop()
    {
        CancellationTokenSource? stream = _stream;
        _stream = null;
        _translations.Cancel();
        if (StreamError)
        {
            Error = null;
        }

        StreamError = false;
        _history.Clear();
        stream?.Cancel();
        Changed?.Invoke();
    }
}
