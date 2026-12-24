using System.Reflection;

namespace DanmakuLite.Updates;

internal static class AppVersion
{
    public const string RepositoryUrl = "https://github.com/gehongyan/DanmakuLite";

    public static string Display { get; } = typeof(AppVersion).Assembly
        .GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion.Split('+')[0];

    public static Version Current { get; } = Version.Parse(Display.Split('-')[0]);
}
