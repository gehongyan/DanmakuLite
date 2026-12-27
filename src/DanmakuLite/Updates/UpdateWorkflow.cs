using System.ComponentModel;
using System.IO;
using System.Security.Cryptography;

namespace DanmakuLite.Updates;

// UI 线程串行推进检查、下载和安装。自动检查只更新提示，手动点击已发现的版本才允许下载。
internal sealed class UpdateWorkflow(
    Func<bool, CancellationToken, Task<UpdateRelease?>> check,
    Func<UpdateRelease, CancellationToken, Task<string>> download,
    Func<string, UpdateRelease, string?> install)
{
    private UpdateRelease? _available;

    internal Version? Version => _available?.Version;
    internal bool Busy { get; private set; }
    internal bool Downloading { get; private set; }
    internal string? Status { get; private set; }
    internal event Action? Changed;

    internal async Task RunAsync(bool manual, bool automaticEnabled, CancellationToken token)
    {
        if (Busy || token.IsCancellationRequested || !manual && !automaticEnabled)
        {
            return;
        }

        Busy = true;
        UpdateRelease? requested = manual ? _available : null;
        Downloading = requested != null;
        Status = Downloading ? "正在下载并校验完整安装包" : null;
        try
        {
            Changed?.Invoke();
            if (requested != null)
            {
                string path = await download(requested, token);
                token.ThrowIfCancellationRequested();
                Status = install(path, requested);
                return;
            }

            UpdateRelease? next = await check(manual, token);
            token.ThrowIfCancellationRequested();
            if (next == null)
            {
                if (manual)
                {
                    Status = "当前已是最新版本";
                }

                return;
            }

            if (_available == null || next.Version > _available.Version)
            {
                _available = next;
            }
        }
        catch (Exception) when (token.IsCancellationRequested)
        {
            // 关闭窗口时无需再次访问已释放的视图。
        }
        catch (Exception error) when (error is InvalidOperationException or IOException or Win32Exception
            or UnauthorizedAccessException or CryptographicException)
        {
            if (manual)
            {
                Status = error is InvalidOperationException ? error.Message : "无法启动更新，请检查安装包及文件权限";
                _available = null;
            }
        }
        finally
        {
            Busy = false;
            Downloading = false;
            if (!token.IsCancellationRequested)
            {
                Changed?.Invoke();
            }
        }
    }
}
