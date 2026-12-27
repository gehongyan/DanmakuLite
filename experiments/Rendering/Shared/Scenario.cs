using System.Globalization;
using DanmakuLite.Bilibili.Messages;

namespace RenderLab;

public static class Scenario
{
    public const int Capacity = 500;
    public const int Width = 400;
    public const int Height = 510;
    public const string Family = "Microsoft YaHei UI";
    public const string Background = "#D9121F30";

    private static readonly string[] Names = ["晚风", "星河", "小雨", "夏天", "橘子", "微光", "远山"];
    private static readonly string[] Medals = ["听歌", "晴空", "晚霞"];
    private static readonly string[] Texts =
    [
        "今天也来听歌了", "谢谢分享", "这个安排太棒了", "晚上好，欢迎来到直播间",
        "这一段旋律好好听，下一首还想点一首轻快的歌，大家一起听吧。", "刚才那首歌叫什么名字呀？",
        "喜欢这个版本，想再听一次。等到下次开播的时候还会唱这首吗？"
    ];

    public static TimelineEntry Create(int number)
    {
        MessageKind kind = (number % 10) switch
        {
            1 => MessageKind.SuperChat,
            3 or 7 => MessageKind.Gift,
            _ => MessageKind.Chat
        };
        int quantity = number % 9 + 1;
        string text = kind == MessageKind.Gift
            ? number % 3 == 0 ? "纸飞机" : "花束"
            : Texts[number % Texts.Length];
        string nickname = Names[number * 3 % Names.Length] + (number % 179).ToString(CultureInfo.InvariantCulture);
        LiveMessage message = new(kind, nickname, text, DateTimeOffset.UnixEpoch,
            number.ToString(CultureInfo.InvariantCulture), quantity,
            kind == MessageKind.Gift ? quantity * 2 : number % 4 == 1 ? 30 : 50)
        {
            Medal = number % 5 == 0 ? null : new FanMedal(Medals[number % Medals.Length], number % 40 + 1),
            WealthLevel = number % 80
        };
        return new TimelineEntry(number, message);
    }
}
