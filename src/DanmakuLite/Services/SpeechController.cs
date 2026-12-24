using System.Collections.ObjectModel;

namespace DanmakuLite.Services;

// All state changes happen on the UI thread. Ignore queued progress from a previous room.
internal sealed class SpeechController(Func<bool> installed, Func<IProgress<int>, CancellationToken, Task> install,
    Func<long, Action<string, bool>, CancellationToken, Task> listen)
{
    private CancellationTokenSource? _download;
    private CancellationTokenSource? _stream;
    private readonly CaptionHistory _history = new();
    private readonly Queue<(long Id, string Text)> _pending = new();
    private Func<string, CancellationToken, Task<string>>? _translate;
    private CancellationTokenSource? _translating;
    private string? _latestTranslation;
    private string? _latestOriginal;
    private long _latestTranslationId;
    private long _retryAfter;
    private long _translatedAt;
    private bool _keepTranslations;

    public event Action? Changed;
    public bool Installed { get; private set; } = installed();
    public bool Installing => _download != null;
    public bool Listening => _stream != null;
    public int Percent { get; private set; }
    public string? Error { get; private set; }
    public bool StreamError { get; private set; }
    public string Caption => Listening && _history.Current.Length == 0 ? "正在连接语音…" : _history.Current;
    public int CaptionsBehind => _history.Behind;
    public ReadOnlyObservableCollection<CaptionLine> CaptionLines => _history.Lines;
    // 仅实时显示的译文不得附到历史行。新一句即使原文相同，也必须等待自己的译文。
    public string? LiveOnlyTranslation => !_keepTranslations && !_history.Reviewing && CaptionLines.Count > 0 &&
        CaptionLines[^1].Id == _latestTranslationId ? Translation : null;
    public string? Translation => _history.Reviewing ? _history.Translation :
        _history.Translation ?? (Environment.TickCount64 - _translatedAt < 8000 ? _latestTranslation : null);
    public string TranslationOriginal => _history.Reviewing ? _history.Current : _latestOriginal ?? Caption;
    public string? TranslationError { get; private set; }

    public void ConfigureTranslation(Func<string, CancellationToken, Task<string>>? translate, bool keepHistory = true)
    {
        CancelTranslations();
        _translate = translate;
        _keepTranslations = keepHistory;
        _history.ClearTranslations();
        Changed?.Invoke();
    }

    private void CancelTranslations()
    {
        var previous = _translating;
        _translating = null;
        _pending.Clear();
        _latestTranslation = _latestOriginal = TranslationError = null;
        _latestTranslationId = 0;
        _retryAfter = 0;
        previous?.Cancel();
    }

    private async void QueueTranslation(long id, string text)
    {
        if (_translate is not { } translate || Environment.TickCount64 < _retryAfter) return;
        // 单路串行。模型首轮加载或网络变慢时只留最近三句，不拖慢收音或积累请求。
        if (_pending.Count == 3) _pending.Dequeue();
        _pending.Enqueue((id, text));
        if (_translating != null) return;
        using var batch = _translating = new CancellationTokenSource();
        try
        {
            while (_pending.TryDequeue(out var line))
            {
                var result = await translate(line.Text, batch.Token);
                if (_translating != batch) return;
                if (_keepTranslations && !_history.SetTranslation(line.Id, result)) continue;
                _latestTranslationId = line.Id;
                _latestOriginal = line.Text;
                _latestTranslation = result;
                _translatedAt = Environment.TickCount64;
                TranslationError = null;
                Changed?.Invoke();
                if (_translating != batch) return;
            }
        }
        catch (Exception error)
        {
            if (_translating != batch) return;
            _pending.Clear();
            _latestOriginal = _latestTranslation = null;
            _latestTranslationId = 0;
            TranslationError = error is InvalidOperationException ? error.Message : "翻译暂不可用，已保留原文";
            _retryAfter = Environment.TickCount64 + 30000;
            Changed?.Invoke();
        }
        finally { if (_translating == batch) _translating = null; }
    }

    public void ScrollCaptions(int steps)
    {
        if (!Listening || steps == 0) return;
        bool moved = false;
        while (steps != 0 && (steps > 0 ? _history.Previous() : _history.Next()))
        {
            steps -= Math.Sign(steps);
            moved = true;
        }
        if (moved) Changed?.Invoke();
    }

    public void ResumeCaptions()
    {
        if (_history.Resume()) Changed?.Invoke();
    }

    public void RefreshModel()
    {
        if (Installing || Listening) return;
        Installed = installed();
        StreamError = false;
        Error = null;
        Percent = 0;
        Changed?.Invoke();
    }

    public async Task InstallAsync()
    {
        if (Installing || Installed) return;
        using var download = _download = new CancellationTokenSource();
        Error = null;
        StreamError = false;
        Percent = 0;
        Changed?.Invoke();
        var progress = new Progress<int>(value =>
        {
            if (_download != download || download.IsCancellationRequested) return;
            Percent = Math.Clamp(value, 0, 100);
            Changed?.Invoke();
        });
        try
        {
            await install(progress, download.Token);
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
        if (!Installed || Listening) return;
        using var stream = _stream = new CancellationTokenSource();
        Error = null;
        StreamError = false;
        _history.Clear();
        Changed?.Invoke();
        IProgress<(string Text, bool Final)> progress = new Progress<(string Text, bool Final)>(line =>
        {
            if (_stream != stream || string.IsNullOrWhiteSpace(line.Text)) return;
            var id = _history.Report(line.Text, line.Final);
            if (id != null) QueueTranslation(id.Value, line.Text);
            Changed?.Invoke();
        });
        try
        {
            await listen(roomId, (text, final) => progress.Report((text, final)), stream.Token);
            if (_stream == stream) Error = "直播间音频已结束";
        }
        catch (Exception ex)
        {
            if (_stream == stream)
                Error = ex is BilibiliException or InvalidOperationException ? ex.Message : "音频连接或识别中断，请重新开启字幕";
        }
        finally
        {
            if (_stream == stream)
            {
                _stream = null;
                CancelTranslations();
                StreamError = Error != null;
                Installed = installed();
                _history.Clear();
                Changed?.Invoke();
            }
        }
    }

    public void Stop()
    {
        var stream = _stream;
        _stream = null;
        CancelTranslations();
        if (StreamError) Error = null;
        StreamError = false;
        _history.Clear();
        stream?.Cancel();
        Changed?.Invoke();
    }
}
