namespace DanmakuLite.Desktop.Preview;

internal static class SampleMessages
{
    private static readonly FanMedal Blue = new("夜航", 27, 3, ColorStart: "#2355A4", ColorEnd: "#4782DE");
    private static readonly FanMedal Violet = new("星光", 18, ColorStart: "#584895", ColorEnd: "#A165BD");

    private static readonly string[] Lines =
    [
        "刚到，今天的歌单有点惊喜！", "窗外在下雨，和这首歌好搭。", "副歌再来一遍吧",
        "前奏一响就听出来了！", "欢迎大家，下一首送给还在路上的你", "耳机戴好了，继续听～",
        "地铁到站，刚好一曲结束。", "我这边也看到月亮了", "第一次听这版编曲，真好听。",
        "这就是周末的感觉吧", "这段钢琴弹得好温柔。", "来签到啦",
        "今天有吉他吗？", "刚收拾好桌子，准备听到下播。", "又是准时打卡的一天",
        "哇，终于等到这首了", "路上的朋友注意安全呀", "最后那个转音好喜欢",
        "阳台上的风很舒服", "能把歌单放在动态里吗？", "今天的和声绝了！",
        "想把这一段循环播放", "听完这首就出发去看海。", "晚上好呀",
        "今晚的第一杯柠檬茶", "这里的鼓点好轻快", "刚打开就听到最喜欢的歌",
        "这一段现场感好强！", "下首歌想听快歌还是慢歌？", "这首适合散步的时候听"
    ];

    private static readonly string[] Wishes =
    [
        "晚风正好，祝今晚演出顺利！", "路过小站，留下一杯热茶。", "今天的歌单很喜欢，辛苦啦！",
        "谢谢你的陪伴，明天见！", "愿大家都能拥有一个好梦。", "期待下一次的吉他专场！"
    ];

    internal static LiveMessage At(int index, long room = SampleRoom.First)
    {
        DateTimeOffset time = DateTimeOffset.Now.AddSeconds(Math.Min(0, index - 95) * 2);
        int round = index / 12;
        string name = SampleRoom.Names[(index + round * 5) % SampleRoom.Names.Length];
        string Line(int offset) => Lines[(round % (Lines.Length / 6)) * 6 + offset];
        string id = $"demo-{index}";
        LiveMessage Chat(string text) => new(MessageKind.Chat, name, text, time, id)
        {
            Event = LiveEventKind.Chat
        };
        LiveMessage Activity(string text, LiveEventKind kind) =>
            new(MessageKind.Interaction, name, text, time, id) { Event = kind };

        return (index % 12) switch
        {
            0 => Chat(Line(0)),
            1 => Activity("关注了主播", LiveEventKind.Follow),
            2 => Chat(Line(1)) with { Medal = Violet },
            3 => new LiveMessage(MessageKind.SuperChat, name, Wishes[round % Wishes.Length], time, id,
                Price: round % 3 == 0 ? 30 : 50)
            {
                Medal = Blue
            },
            4 => Activity("进入了直播间", LiveEventKind.GuardEntry) with { Medal = Blue, GuardLevel = 3 },
            5 => Chat(Line(2)) with { WealthLevel = 26, Medal = Blue, Event = LiveEventKind.GuardChat },
            6 => Activity("给主播点了赞", LiveEventKind.Like),
            7 => round % 2 == 0
                ? new LiveMessage(MessageKind.Gift, name, "小星星", time, id, Count: 10, Price: 10) { Medal = Violet }
                : new LiveMessage(MessageKind.Gift, name, "小花束", time, id, Count: 3, Price: 6),
            8 => Chat(Line(3)),
            9 when round % 2 == 0 => Chat(Line(4)) with { Nickname = SampleRoom.Host(room), UserId = room },
            9 => Chat(Line(4)),
            10 => Activity("进入了直播间", LiveEventKind.Enter) with { WealthLevel = 12 },
            _ => Chat(Line(5)) with { Medal = Blue }
        };
    }
}
