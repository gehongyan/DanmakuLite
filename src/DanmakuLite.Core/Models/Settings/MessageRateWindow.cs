namespace DanmakuLite.Models.Settings;

internal static class MessageRateWindow
{
    internal const int Default = 2;
    internal const int Maximum = 10;
    internal static IReadOnlyList<int> Choices { get; } = Array.AsReadOnly<int>([1, Default, 5, Maximum]);

    internal static string Label(int seconds) => seconds == 1 ? "逐秒" : $"{seconds} 秒均值";
}
