using DanmakuLite.Bilibili.Api;
using DanmakuLite.Bilibili.Rooms;

namespace DanmakuLite.Bilibili.Tests.Rooms;

public class RoomSearchTests
{
    [Fact]
    public void LiveStarsComeFirstThenLastVisitAndFrequentRooms()
    {
        IEnumerable<Room> rooms = Enumerable.Range(1, 5).Select(i => new Room(i, 10 + i, $"主播{i}", "", i != 5, null));
        Dictionary<long, int> visits = new()
        { [4] = 8, [3] = 2, [5] = 50 };
        IEnumerable<Room> ranked = RoomSearch.Filter(rooms, "", new HashSet<long> { 1, 5 }, [2, 3, 4], visits);
        Assert.Equal([1L, 2L, 4L, 3L, 5L], ranked.Select(x => x.RoomId));
    }

    [Theory]
    [InlineData(" 120 ")]
    [InlineData("https://live.bilibili.com/120?from=abc")]
    [InlineData("live.bilibili.com/blanc/120/")]
    public void ParsesRoomNumbers(string value)
    {
        Assert.True(RoomSearch.TryParseRoom(value, out long id));
        Assert.Equal(120, id);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("https://live.bilibili.com.evil.test/120")]
    [InlineData("https://example.org@live.bilibili.com/120")]
    [InlineData("https://live.bilibili.com/120/2")]
    [InlineData("99999999999999999999999999999")]
    public void RejectsInvalidNumbersAndHosts(string value) => Assert.False(RoomSearch.TryParseRoom(value, out _));

    [Fact]
    public void LiveRoomsOutrankOfflineStarsAndSearchIncludesTitles()
    {
        Room[] source = new[] {
            new Room(1, 10, "小蓝", "旧标题", false, null),
            new Room(2, 20, "乐乐", "蓝天", true, null),
            new Room(3, 30, "阿蓝", "新标题", true, null),
            new Room(4, 40, "小绿", "画画", true, null)
        };
        IEnumerable<Room> filtered = RoomSearch.Filter(source, "蓝", new HashSet<long> { 1, 3 }, [2]);
        Assert.Equal(new long[] { 3, 2, 1 }, filtered.Select(r => r.RoomId));
    }
}
