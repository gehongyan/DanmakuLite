using DanmakuLite.Bilibili.Api;
using DanmakuLite.Bilibili.Messages;
using DanmakuLite.Services.Rooms;

namespace DanmakuLite.Tests.Shared;

// 两个 UI 测试使用相同的离线账号。任何操作都不会访问网络。
internal sealed class ComposerStub : IComposerApi
{
    internal static readonly ComposerTarget Room = new(101, 10, 71);
    internal static readonly FanMedal Sky = new("夜航", 27, 3, ColorStart: "#2355A4", ColorEnd: "#4782DE");
    internal static readonly FanMedal Star = new("星光", 18, ColorStart: "#584895", ColorEnd: "#A165BD");

    internal IReadOnlyList<OwnedMedal> Wall { get; set; } =
    [
        new(2, 20, "月光邮局", Star, true),
        new(1, 10, "柚子电台", Sky, false),
        new(3, 30, "晴川与橘子汽水", new FanMedal("汽水", 12, ColorStart: "#387C63", ColorEnd: "#2A9975"), false)
    ];

    internal RoomMedals Current { get; set; } = new(Star, 2, 2);
    internal ComposerProfile Profile => new(80, new DanmakuStyle(0x72d4ff, 1), Current);
    internal LikePolicy Policy { get; set; } = new(false, TimeSpan.FromMilliseconds(350), TimeSpan.FromSeconds(5), 3);
    internal int WallRequests { get; private set; }
    internal int Reads { get; private set; }
    internal int PreferenceRequests { get; private set; }
    internal bool PreferRoom { get; set; }
    internal int PageSize { get; set; } = 50;
    internal Func<MedalCursor, CancellationToken, Task<MedalPage>>? OnPage { get; set; }
    internal int OptionRequests { get; private set; }
    internal int PolicyRequests { get; private set; }
    internal List<(long Medal, bool Wear)> Changes { get; } = [];
    internal List<int> Colors { get; } = [];
    internal List<int> Modes { get; } = [];
    internal List<int> Likes { get; } = [];
    internal List<string> Messages { get; } = [];
    internal int Expired { get; private set; }
    internal Func<CancellationToken, Task>? OnColor { get; set; }
    internal Func<CancellationToken, Task>? OnLike { get; set; }
    internal Func<CancellationToken, Task<RoomMedals>>? OnRead { get; set; }

    internal ComposerSession Open(TimeProvider? clock = null, bool live = true)
    {
        ComposerSession session = new(this, Room, Messages.Add, () => Expired++, clock);
        session.Likes.SetLive(live);
        session.ObserveProfile()(Profile);
        return session;
    }

    public Task<MedalPage> GetMedalsAsync(ComposerTarget target, MedalCursor cursor, CancellationToken ct)
    {
        WallRequests++;
        if (OnPage != null)
        {
            return OnPage(cursor, ct);
        }

        OwnedMedal[] items = Wall.Skip((cursor.Page - 1) * PageSize).Take(PageSize).ToArray();
        MedalCursor? next = cursor.Page * PageSize < Wall.Count ? new MedalCursor(cursor.Page + 1, 0) : null;
        return Task.FromResult(new MedalPage(items, next));
    }

    public Task<bool> PrefersRoomMedalAsync(ComposerTarget target, CancellationToken ct)
    {
        PreferenceRequests++;
        return Task.FromResult(PreferRoom);
    }

    internal void AddMedals(int count) =>
        Wall = Wall.Concat(Enumerable.Range(Wall.Count + 1, count).Select(i =>
            new OwnedMedal(i, i + 100, $"Host{i}", new FanMedal($"灯{i}", 5), false))).ToArray();

    public Task<RoomMedals> GetRoomMedalsAsync(ComposerTarget target, CancellationToken ct)
    {
        Reads++;
        return OnRead?.Invoke(ct) ?? Task.FromResult(Current);
    }

    public Task SetMedalAsync(ComposerTarget target, long medalId, bool wear, CancellationToken ct)
    {
        Changes.Add((medalId, wear));
        Wall = Wall.Select(item => item with { Worn = wear && item.Id == medalId }).ToArray();
        Current = wear ? new RoomMedals(Wall.Single(item => item.Worn).Badge, medalId, medalId)
            : new RoomMedals(null, 0, 0);
        return Task.CompletedTask;
    }

    public Task<DanmakuOptions> GetOptionsAsync(ComposerTarget target, CancellationToken ct)
    {
        OptionRequests++;
        return Task.FromResult(new DanmakuOptions(
        [
            new(0xffffff, "白色", true, "普通"), new(0x72d4ff, "天蓝", true, "普通"),
            new(0xff7199, "粉色", true, "普通"), new(0x9aeab0, "薄荷", true, "普通"),
            new(0x9966ff, "紫色", false, "航海"), new(0xffbf48, "金色", false, "航海")
        ], [new(1, "滚动", true), new(5, "顶部", false), new(4, "底部", true)]));
    }

    public Task SetColorAsync(ComposerTarget target, int color, CancellationToken ct)
    {
        Colors.Add(color);
        return OnColor?.Invoke(ct) ?? Task.CompletedTask;
    }

    public Task SetModeAsync(ComposerTarget target, int mode, CancellationToken ct)
    {
        Modes.Add(mode);
        return Task.CompletedTask;
    }

    public Task<LikePolicy> GetLikePolicyAsync(ComposerTarget target, CancellationToken ct)
    {
        PolicyRequests++;
        return Task.FromResult(Policy);
    }

    public Task LikeAsync(ComposerTarget target, int clicks, CancellationToken ct)
    {
        Likes.Add(clicks);
        return OnLike?.Invoke(ct) ?? Task.CompletedTask;
    }
}
