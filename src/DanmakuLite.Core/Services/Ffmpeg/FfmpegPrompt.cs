namespace DanmakuLite.Services.Ffmpeg;

internal static class FfmpegPrompt
{
    internal static string Describe(FfmpegSource source, string? failure)
    {
        if (source == FfmpegSource.Portable && PortableFfmpeg.InstallDirectory == null)
        {
            throw new InvalidOperationException("没有可用的本机安装目录，请手动选择 ffmpeg.exe。");
        }

        string description = source switch
        {
            FfmpegSource.WinGet =>
                "使用 WinGet 从 winget 源为当前用户安装 Gyan.FFmpeg.Essentials？\n\n由 WinGet 管理安装目录和命令链接，不升级已有版本。",
            FfmpegSource.Chocolatey =>
                "使用 Chocolatey 从社区源安装 ffmpeg？\n\n确认后将接受软件包许可并运行社区安装脚本，由 Chocolatey 管理安装位置。浮幕不会主动请求管理员权限。",
            _ => $"从 GitHub 上的 GyanD/codexffmpeg 下载 FFmpeg {PortableFfmpeg.Version} Essentials？\n\n"
                + "约 114 MiB。校验 SHA-256 后仅提取 ffmpeg.exe，不修改 PATH。\n\n"
                + $"安装目录\n{PortableFfmpeg.InstallDirectory}"
        };
        return (failure ?? "字幕需要 FFmpeg，本机尚未检测到。") + "\n\n" + description;
    }
}
