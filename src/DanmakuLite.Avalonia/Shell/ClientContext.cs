using DanmakuLite.Desktop.Controls.Images;
using DanmakuLite.Desktop.Preview;
using DanmakuLite.Services.Accounts;
using DanmakuLite.Services.Persistence;
using DanmakuLite.Services.Rooms;
using DanmakuLite.Shell;

namespace DanmakuLite.Desktop.Shell;

// 同一窗口内只有一份客户端、账号和房间流。离线演示不创建网络客户端或用户存储。
internal sealed class ClientContext : IDisposable
{
    private readonly CancellationTokenSource _lifetime = new();
    private readonly IRoomStream _stream;

    internal ClientContext(bool demo, double width, double height, bool play = true, LocalStore? storage = null)
    {
        Demo = demo;
        Images = new ImageCache(demo);
        if (demo)
        {
            SampleRoom sample = new(play);
            _stream = sample;
            Accounts = sample;
            Directory = sample;
            Rankings = sample;
            Settings = new AppSettings { Width = 790, Height = 536, Opacity = 96, OnTop = false };
            Settings.SwitchPreset(DisplayPreset.Streamer);
            return;
        }

        Store = storage ?? new LocalStore();
        Settings = Store.ReadSettings(width, height);
        Client = new BilibiliClient();
        _stream = new BilibiliRoomStream(Client);
        Accounts = Login = new AccountSession(Store, Client);
        Directory = Client;
        Rankings = Client;
    }

    internal bool Demo { get; }
    internal AppSettings Settings { get; }
    internal ImageCache Images { get; }
    internal LocalStore? Store { get; }
    internal BilibiliClient? Client { get; }
    internal IAccountState Accounts { get; }
    internal AccountSession? Login { get; }
    internal IRoomDirectory Directory { get; }
    internal IRoomRankSource Rankings { get; }
    internal CancellationToken Lifetime => _lifetime.Token;

    internal DanmakuLimitMonitor CreateLimits(Action<int?> display) => new(_stream.GetComposerProfileAsync, display);

    internal RoomCoordinator CreateRoom(IRoomHost host, Action<string> status, DanmakuLimitMonitor limits)
    {
        PresenceMonitor presence = Client == null
            ? new PresenceMonitor(static (_, _, _, _) => Task.CompletedTask, status)
            : new PresenceMonitor((room, user, update, ct) =>
                Client.MaintainPresenceWithProfileAsync(room, user, update, limits.ObservePresence(ct), ct), status);
        return new RoomCoordinator(host, Settings, Accounts, _stream, presence, limits);
    }

    public void Dispose()
    {
        Login?.CancelRestore();
        _lifetime.Cancel();
        Images.Dispose();
        Client?.Dispose();
        _lifetime.Dispose();
    }
}
