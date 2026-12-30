using System.ComponentModel;
using System.Security.Cryptography;

namespace DanmakuLite.Updates;

// 只在 UI 线程推进状态。手动切换可取同版本，且不会修改正常检查已发现的更新。
internal sealed class UpdateWorkflow(
    Func<UpdateSource, UpdateChannel?, CancellationToken, Task<UpdateRelease?>> check,
    Func<UpdateSource, UpdateRelease, UpdateArtifact, Action<string>, CancellationToken, Task<PreparedUpdate>> prepare,
    Func<PreparedUpdate, UpdateRelease, bool, string?> install,
    Func<string, Task<bool>> confirm,
    Func<UpdateChannel, bool>? supports = null,
    UpdateSource initialSource = UpdateSource.GitHub)
{
    private readonly Func<UpdateChannel, bool> _supports = supports ?? RuntimeAvailability.Supports;
    private UpdateRelease? _available;
    private UpdateRetry? _retry;

    internal UpdateSource Source { get; private set; } = Enum.IsDefined(initialSource)
        ? initialSource : UpdateSource.GitHub;
    internal Version? Version => _available?.Version;
    internal bool Busy { get; private set; }
    internal bool Downloading { get; private set; }
    internal string? Status { get; private set; }
    internal string? RetryQuestion => _retry?.Question(Source.Alternative());
    internal string Button => Busy ? Downloading ? "下载中…" : "检查中…"
        : Version == null ? "检查更新" : $"更新至 {Version}";
    internal event Action? Changed;
    internal event Action<UpdateSource>? SourceChanged;
    internal event Action<string>? BackgroundCheckFailed;

    internal void SelectSource(UpdateSource source)
    {
        if (!Busy && Enum.IsDefined(source) && source != Source)
        {
            _retry = null;
            Status = null;
            RememberSource(source);
            Changed?.Invoke();
        }
    }

    private void RememberSource(UpdateSource source)
    {
        if (source != Source)
        {
            Source = source;
            _available = null;
            SourceChanged?.Invoke(source);
        }
    }

    internal void DismissRetry()
    {
        if (!Busy && _retry != null)
        {
            _retry = null;
            Changed?.Invoke();
        }
    }

    internal Task RetryAsync(CancellationToken token) =>
        _retry is { } retry && !Busy && !token.IsCancellationRequested
            ? RunCoreAsync(true, retry.SwitchTo, token, retry)
            : Task.CompletedTask;

    internal Task RunAsync(
        bool manual,
        bool automaticEnabled,
        CancellationToken token,
        UpdateChannel? switchTo = null)
    {
        if (Busy || token.IsCancellationRequested || !manual && !automaticEnabled
            || switchTo != null && (!manual || switchTo == UpdateChannel.Current))
        {
            return Task.CompletedTask;
        }

        return RunCoreAsync(manual, switchTo, token, null);
    }

    private async Task RunCoreAsync(bool manual, UpdateChannel? switchTo, CancellationToken token, UpdateRetry? retry)
    {
        UpdateSource source = retry == null ? Source : Source.Alternative();
        UpdateRelease? download = manual && switchTo == null && retry == null ? _available : null;
        Busy = true;
        Downloading = download != null;
        Status = null;
        _retry = null;
        try
        {
            download ??= await CheckForDownloadAsync(source, switchTo, manual, retry, token);
            if (download != null)
            {
                Downloading = true;
                await DownloadAndInstallAsync(source, download, switchTo != null, token);
            }
        }
        catch (Exception) when (token.IsCancellationRequested)
        {
            // 关闭窗口时无需再次访问已释放的视图。
        }
        catch (UpdateSourceException error)
        {
            Status = $"{source.DisplayName()} · {error.Message}";
            if (retry == null)
            {
                _retry = new UpdateRetry(switchTo, download);
                if (!manual)
                {
                    BackgroundCheckFailed?.Invoke(
                        $"{source.DisplayName()} 检查更新失败，可在设置中切换到{source.Alternative().DisplayName()}重试");
                }
            }
            else
            {
                Status += $" 已保留原更新源 {Source.DisplayName()}。";
            }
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

    private async Task<UpdateRelease?> CheckForDownloadAsync(
        UpdateSource source,
        UpdateChannel? switchTo,
        bool manual,
        UpdateRetry? retry,
        CancellationToken token)
    {
        Changed?.Invoke();
        UpdateRelease? next = await check(source, switchTo, token);
        token.ThrowIfCancellationRequested();
        if (retry != null && !retry.Matches(next, _available))
        {
            Status = $"{source.DisplayName()} 暂未提供匹配的安装包，已保留原更新源";
            return null;
        }

        if (switchTo != null)
        {
            if (next == null || next.Channel != switchTo
                || !next.IsEligible(AppVersion.Current, UpdateChannel.Current, true)
                || _available != null && next.Version < _available.Version)
            {
                throw new UpdateSourceException("所选通道暂无可用的同版或新版安装包。");
            }
            return next;
        }

        if (retry?.Download != null)
        {
            return next;
        }

        // 检查更新的重试只能刷新可用版本，不能自动进入下载和安装。
        if (source != Source)
        {
            RememberSource(source);
            Status = $"已切换到{source.DisplayName()}";
        }

        if (next == null && manual)
        {
            Status = "当前已是最新版本";
        }
        if (next?.Channel == UpdateChannel.Current && (_available == null || next.Version > _available.Version))
        {
            _available = next;
        }
        return null;
    }

    private async Task DownloadAndInstallAsync(
        UpdateSource source,
        UpdateRelease release,
        bool switching,
        CancellationToken token)
    {
        if (switching && !_supports(release.Channel))
        {
            Status = $"此通道{release.Channel.Requirement}，请先安装运行时，或选择自包含";
            return;
        }

        UpdateArtifact artifact = UpdateClient.Choose(release);
        if (!await confirm($"更新源为 {source.DisplayName()}。\n{release.Prompt(switching, artifact)}"))
        {
            return;
        }
        token.ThrowIfCancellationRequested();
        string kind = artifact.From == null ? "完整包" : "增量包";
        ShowStatus($"正在下载{kind}（{artifact.DisplaySize}）");
        using PreparedUpdate prepared = await prepare(source, release, artifact, ShowStatus, token);
        token.ThrowIfCancellationRequested();
        if (switching && !_supports(release.Channel))
        {
            Status = "运行时不可用，已取消切换。请检查运行时或选择自包含";
            return;
        }
        RememberSource(source);
        if (!switching)
        {
            _available = release;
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
