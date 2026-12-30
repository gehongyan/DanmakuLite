namespace DanmakuLite.Updates;

internal static class UpdateSourceExtensions
{
    internal static string DisplayName(this UpdateSource source) => source switch
    {
        UpdateSource.GitHub => "GitHub",
        UpdateSource.Domestic => "国内镜像",
        _ => throw new ArgumentOutOfRangeException(nameof(source))
    };

    internal static UpdateSource Alternative(this UpdateSource source) => source switch
    {
        UpdateSource.GitHub => UpdateSource.Domestic,
        UpdateSource.Domestic => UpdateSource.GitHub,
        _ => throw new ArgumentOutOfRangeException(nameof(source))
    };
}
