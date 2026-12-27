namespace DanmakuLite.Services.Captions;

// 只排队定稿的句子。串行翻译与收音独立，网络慢时保留最新几句，切房或切换服务后丢弃旧回复。
internal sealed class CaptionTranslationQueue(CaptionHistory history, Func<long>? milliseconds = null)
{
    private const int Capacity = 3;
    private const int LiveDuration = 8_000;
    private const int RetryDelay = 30_000;
    private readonly Queue<(long Id, string Text)> _pending = new();
    private Func<string, CancellationToken, Task<string>>? _translate;
    private CancellationTokenSource? _active;
    private CaptionLine? _latest;
    private long _retryAfter;
    private long _translatedAt;
    private bool _keepHistory;

    private long Now => milliseconds?.Invoke() ?? Environment.TickCount64;

    internal event Action? Changed;

    internal string? Error { get; private set; }
    internal string? Current => history.Reviewing
        ? history.Translation
        : history.Translation ?? (Now - _translatedAt < LiveDuration ? _latest?.Translation : null);
    internal string? Original => history.Reviewing ? history.Current : _latest?.Text;

    // 仅实时显示的译文不能进入回看列表。即使相邻两句原文相同，也要按句子编号区分。
    internal string? LiveOnly =>
        !_keepHistory && !history.Reviewing && history.Lines.Count > 0 &&
        _latest != null && history.Lines[^1].Id == _latest.Id ? Current : null;

    internal void Configure(Func<string, CancellationToken, Task<string>>? translate, bool keepHistory)
    {
        Cancel();
        _translate = translate;
        _keepHistory = keepHistory;
        history.ClearTranslations();
        Changed?.Invoke();
    }

    internal void Cancel()
    {
        CancellationTokenSource? previous = _active;
        _active = null;
        _pending.Clear();
        _latest = null;
        Error = null;
        _retryAfter = 0;
        previous?.Cancel();
    }

    internal async Task EnqueueAsync(long id, string text)
    {
        if (_translate is not { } translate || Now < _retryAfter)
        {
            return;
        }

        if (_pending.Count == Capacity)
        {
            _pending.Dequeue();
        }

        _pending.Enqueue((id, text));
        if (_active != null)
        {
            return;
        }

        using CancellationTokenSource batch = new();
        _active = batch;
        try
        {
            while (_active == batch && _pending.TryDequeue(out (long Id, string Text) line))
            {
                string result = await translate(line.Text, batch.Token);
                if (_active != batch)
                {
                    return;
                }

                if (_keepHistory && !history.SetTranslation(line.Id, result))
                {
                    continue;
                }

                _latest = new CaptionLine(line.Id, line.Text, result);
                _translatedAt = Now;
                Error = null;
                Changed?.Invoke();
            }
        }
        catch (Exception error)
        {
            if (_active != batch)
            {
                return;
            }

            _pending.Clear();
            _latest = null;
            Error = error is InvalidOperationException ? error.Message : "翻译暂不可用，已保留原文";
            _retryAfter = Now + RetryDelay;
            Changed?.Invoke();
        }
        finally
        {
            if (_active == batch)
            {
                _active = null;
            }
        }
    }
}
