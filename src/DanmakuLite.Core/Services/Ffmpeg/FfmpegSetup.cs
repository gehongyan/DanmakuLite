using System.IO;
using DanmakuLite.Bilibili.Audio;

namespace DanmakuLite.Services.Ffmpeg;

internal sealed class FfmpegSetup(Func<string?, string?> find, Func<FfmpegSource, bool> available,
    Func<FfmpegSource, CancellationToken, Task> install)
{
    internal FfmpegSetup() : this(Find, Available, InstallAsync) { }

    internal static string? Find(string? preferred)
    {
        // 用户指定的路径失效时保留选择，不静默改用其他来源。
        if (!string.IsNullOrWhiteSpace(preferred))
        {
            return FfmpegLocator.Find(preferred);
        }

        return FfmpegLocator.Find() ?? (PortableFfmpeg.InstallDirectory is { } folder
            ? FfmpegLocator.Find(Path.Combine(folder, "ffmpeg.exe")) : null);
    }

    private static bool Available(FfmpegSource source) => source switch
    {
        FfmpegSource.WinGet => FfmpegInstaller.IsAvailable,
        FfmpegSource.Chocolatey => FfmpegInstaller.IsChocolateyAvailable,
        FfmpegSource.Portable => true,
        _ => false
    };

    private static async Task InstallAsync(FfmpegSource source, CancellationToken ct)
    {
        if (source == FfmpegSource.Portable)
        {
            await PortableFfmpeg.InstallAsync(ct);
            return;
        }
        int code = source == FfmpegSource.WinGet
            ? await FfmpegInstaller.InstallAsync(ct)
            : await FfmpegInstaller.InstallWithChocolateyAsync(ct);
        if (code != 0)
        {
            throw new InvalidOperationException($"{source} 安装未完成（0x{code:X8}）。");
        }
    }

    internal Task<string?> EnsureAsync(string? preferred, Func<FfmpegSource, string?, bool> confirm,
        Action<FfmpegSource> started, CancellationToken ct) =>
        EnsureWithPromptAsync(preferred, (source, failure) => Task.FromResult(confirm(source, failure)), started, ct);

    internal async Task<string?> EnsureWithPromptAsync(string? preferred, Func<FfmpegSource, string?, Task<bool>> confirm,
        Action<FfmpegSource> started, CancellationToken ct)
    {
        string? path = await Task.Run(() => find(preferred), ct);
        ct.ThrowIfCancellationRequested();
        if (path != null)
        {
            return path;
        }

        if (!string.IsNullOrWhiteSpace(preferred))
        {
            throw new InvalidOperationException("指定的 FFmpeg 不可用，请重新选择文件或点「自动检测」。");
        }

        string? failure = null;
        foreach (FfmpegSource source in Enum.GetValues<FfmpegSource>())
        {
            ct.ThrowIfCancellationRequested();
            if (source != FfmpegSource.Portable && !available(source))
            {
                continue;
            }

            if (!await confirm(source, failure))
            {
                return null;
            }

            ct.ThrowIfCancellationRequested();
            started(source);
            try
            {
                await install(source, ct);
                ct.ThrowIfCancellationRequested();
                path = await Task.Run(() => find(null), ct);
                ct.ThrowIfCancellationRequested();
                if (path != null)
                {
                    return path;
                }

                failure = "安装后仍未找到 ffmpeg.exe。";
            }
            catch (InvalidOperationException error)
            {
                ct.ThrowIfCancellationRequested();
                failure = error.Message;
            }
        }
        throw new InvalidOperationException(failure ?? "未找到 FFmpeg，请选择本机的 ffmpeg.exe。");
    }
}
