using System.Reflection;

namespace DanmakuLite.Updates;

internal static class AppVersion
{
    public const string RepositoryUrl = "https://github.com/gehongyan/DanmakuLite";

    public static string Display { get; } = typeof(AppVersion).Assembly
        .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0] ?? "未知";

    private static readonly Version? Parsed = Version.TryParse(Display.Split('-')[0], out Version? version)
        ? version : null;

    public static Version Current => Parsed ?? throw new InvalidOperationException("无法识别当前版本，已停止更新。");
}
