using System.Text;
using DanmakuLite.ViewModels;

namespace DanmakuLite.Translation;

// 只在列表的 UI 线程上调度。译文仅附着在当前行，不写入房间时间线。
internal sealed class IncomingChatTranslation(Func<long>? milliseconds = null)
{
    private readonly Queue<(ChatLine Line, string Text)> _pending = new();
    private Func<string, CancellationToken, Task<string>>? _translate;
    private CancellationTokenSource? _current;
    private bool _filterChanged;
    private bool _showOriginal;
    private long _nextRequest;
    private long _retryAfter;
    private long Now => milliseconds?.Invoke() ?? Environment.TickCount64;

    internal event Action<string>? Failed;
    internal bool Enabled => _translate != null;

    internal void Configure(Func<string, CancellationToken, Task<string>>? translate, bool showOriginal)
    {
        Cancel();
        _translate = translate;
        _showOriginal = showOriginal;
        _retryAfter = 0;
    }

    internal void Cancel()
    {
        _pending.Clear();
        CancellationTokenSource? request = _current;
        _current = null;
        request?.Cancel();
    }

    internal void Enqueue(ChatLine line)
    {
        if (_translate == null || line.Kind != MessageKind.Chat || line.Translation != null || Now < _retryAfter ||
            line.Event is LiveEventKind.EmoticonChat or LiveEventKind.GuardEmoticonChat)
        {
            return;
        }

        string text = line.Text;
        if (line.Emoticons != null)
        {
            foreach (ChatEmoticon item in line.Emoticons)
            {
                if (item.Label.Length > 0)
                {
                    text = text.Replace(item.Label, " ", StringComparison.Ordinal);
                }
            }
        }

        text = text.Trim();
        if (text.Length == 0 || !text.EnumerateRunes().Any(Rune.IsLetter))
        {
            return;
        }

        if (_pending.Count == 3)
        {
            _pending.Dequeue();
        }

        _pending.Enqueue((line, text));
    }

    // 切换标签会暂时移除行容器，即使切回「全部」也要等下一轮布局才能判断可见性。
    internal void OnFilterChanged() => _filterChanged = true;

    internal async Task TickAsync(Func<ChatLine, bool> visible)
    {
        if (_translate == null || _current != null || _pending.Count == 0 || Now < _nextRequest)
        {
            return;
        }

        while (_pending.TryDequeue(out (ChatLine Line, string Text) item))
        {
            if (!visible(item.Line))
            {
                continue;
            }

            using CancellationTokenSource request = _current = new CancellationTokenSource();
            _filterChanged = false;
            _nextRequest = Now + 1000;
            try
            {
                string result = await _translate(item.Text, request.Token);
                if (_current == request && (_filterChanged || visible(item.Line)) && !string.IsNullOrWhiteSpace(result))
                {
                    item.Line.SetTranslation(result, _showOriginal);
                }
            }
            catch (Exception) when (_current != request) { }
            catch (Exception)
            {
                _pending.Clear();
                _retryAfter = Now + 60_000;
                Failed?.Invoke("弹幕翻译失败，已暂停 1 分钟，请检查翻译服务设置。");
            }
            finally
            {
                if (_current == request)
                {
                    _current = null;
                }
            }
            return;
        }
    }
}
