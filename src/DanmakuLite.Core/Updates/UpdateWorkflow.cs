using System.ComponentModel;
using System.Security.Cryptography;

namespace DanmakuLite.Updates;

// 只在 UI 线程推进状态。手动切换可取同版本，且不会修改正常检查已发现的更新。
internal sealed class UpdateWorkflow(
    Func<bool, UpdateChannel?, CancellationToken, Task<UpdateRelease?>> check,
    Func<UpdateRelease, UpdateArtifact, Action<string>, CancellationToken, Task<PreparedUpdate>> prepare,
    Func<PreparedUpdate, UpdateRelease, bool, string?> install,
    Func<string, Task<bool>> confirm,
    Func<UpdateChannel, bool>? supports = null)
{
    private readonly Func<UpdateChannel, bool> _supports = supports ?? RuntimeAvailability.Supports;
    private UpdateRelease? _available;

    internal Version? Version => _available?.Version;
    internal bool Busy { get; private set; }
    internal bool Downloading { get; private set; }
    internal string? Status { get; private set; }
    internal string Button => Busy ? Downloading ? "下载中…" : "检查中…"
        : Version == null ? "检查更新" : $"更新至 {Version}";
    internal event Action? Changed;

    internal async Task RunAsync(
        bool manual,
        bool automaticEnabled,
        CancellationToken token,
        UpdateChannel? switchTo = null)
    {
        if (Busy || token.IsCancellationRequested || !manual && !automaticEnabled
            || switchTo != null && (!manual || switchTo == UpdateChannel.Current))
        {
            return;
        }

        Busy = true;
        UpdateRelease? requested = manual && switchTo == null ? _available : null;
        Downloading = requested != null;
        Status = null;
        try
        {
            if (requested != null)
            {
                await DownloadAndInstallAsync(requested, false, token);
                return;
            }

            Changed?.Invoke();
            UpdateRelease? next = await check(manual, switchTo, token);
            token.ThrowIfCancellationRequested();
            if (switchTo != null)
            {
                if (next == null || next.Channel != switchTo
                    || !next.IsEligible(AppVersion.Current, UpdateChannel.Current, true)
                    || _available != null && next.Version < _available.Version)
                {
                    Status = "所选通道暂无可用的同版或新版安装包";
                    return;
                }

                Downloading = true;
                await DownloadAndInstallAsync(next, true, token);
                return;
            }

            if (next == null)
            {
                if (manual)
                {
                    Status = "当前已是最新版本";
                }
                return;
            }

            if (next.Channel == UpdateChannel.Current && (_available == null || next.Version > _available.Version))
            {
                _available = next;
            }
        }
        catch (Exception) when (token.IsCancellationRequested)
        {
            // 关闭窗口时无需再次访问已释放的视图。
        }
        catch (Exception error) when (error is InvalidOperationException or IOException or Win32Exception
            or UnauthorizedAccessException or CryptographicException or System.Security.SecurityException)
        {
            if (manual)
            {
                Status = error is InvalidOperationException ? error.Message : "无法启动更新，请检查安装包及文件权限";
                if (switchTo == null)
                {
                    _available = null;
                }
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

    private async Task DownloadAndInstallAsync(UpdateRelease release, bool switching, CancellationToken token)
    {
        if (switching && !_supports(release.Channel))
        {
            Status = $"此通道{release.Channel.Requirement}，请先安装运行时，或选择自包含";
            return;
        }

        UpdateArtifact artifact = UpdateClient.Choose(release);
        if (!await confirm(release.Prompt(switching, artifact)))
        {
            return;
        }
        token.ThrowIfCancellationRequested();
        string kind = artifact.From == null ? "完整包" : "增量包";
        ShowStatus($"正在下载{kind}（{artifact.DisplaySize}）");
        using PreparedUpdate prepared = await prepare(release, artifact, ShowStatus, token);
        token.ThrowIfCancellationRequested();
        if (switching && !_supports(release.Channel))
        {
            Status = "运行时不可用，已取消切换。请检查运行时或选择自包含";
            return;
        }
        Status = install(prepared, release, switching);

        void ShowStatus(string message)
        {
            if (!token.IsCancellationRequested)
            {
                Status = message;
                Changed?.Invoke();
            }
        }
    }
}
