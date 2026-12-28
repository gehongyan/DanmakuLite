using DanmakuLite.Services.Images;

namespace DanmakuLite.ViewModels.Settings;

// 一个设置页只保留一个实例。重新打开时可复用正在进行的清理，避免重复扫描。
internal sealed class ImageCacheViewModel(
    Func<CancellationToken, Task<long>> measure,
    Func<CancellationToken, Task<long>> clear)
{
    internal const string Help = "清除内存和磁盘中的图片缓存，保留字幕模型、登录状态和设置。";
    private CancellationTokenSource? _measurement;

    internal ImageCacheViewModel() : this(CdnImages.GetCacheSizeAsync, CdnImages.ClearCacheAsync) { }

    internal event Action? Changed;
    internal string Status { get; private set; } = "正在计算…";
    internal bool IsClearing { get; private set; }

    internal async Task RefreshAsync()
    {
        if (IsClearing || _measurement != null)
        {
            return;
        }

        using CancellationTokenSource request = new();
        _measurement = request;
        try
        {
            long bytes = await measure(request.Token);
            if (!request.IsCancellationRequested)
            {
                SetStatus(FormatSize(bytes));
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or OperationCanceledException)
        {
            if (!request.IsCancellationRequested)
            {
                SetStatus("无法读取占用");
            }
        }
        finally
        {
            if (_measurement == request)
            {
                _measurement = null;
            }
        }
    }

    internal async Task ClearAsync()
    {
        if (IsClearing)
        {
            return;
        }

        IsClearing = true;
        _measurement?.Cancel();
        _measurement = null;
        SetStatus("正在清除…");
        string result;
        try
        {
            long remaining = await clear(CancellationToken.None);
            result = remaining == 0 ? "已清除 · 0 B" : $"剩余 {FormatSize(remaining)}";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or OperationCanceledException)
        {
            result = "清除失败，请重试";
        }
        finally
        {
            IsClearing = false;
        }
        SetStatus(result);
    }

    private void SetStatus(string text)
    {
        Status = text;
        Changed?.Invoke();
    }

    private static string FormatSize(long bytes) => bytes switch
    {
        < 1024 => $"{bytes} B",
        < 1024 * 1024 => $"{bytes / 1024d:0.#} KiB",
        _ => $"{bytes / (1024d * 1024):0.#} MiB"
    };
}
