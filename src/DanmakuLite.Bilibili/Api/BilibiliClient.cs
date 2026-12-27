using System.Text.Json;
using DanmakuLite.Bilibili.Audio;
using DanmakuLite.Bilibili.Authentication;
using DanmakuLite.Bilibili.Messages;
using DanmakuLite.Bilibili.Protocol;
using static DanmakuLite.Bilibili.Api.ApiFields;
using static DanmakuLite.Bilibili.Api.BilibiliTransport;

namespace DanmakuLite.Bilibili.Api;

public sealed class BilibiliClient : IRoomDirectory, IDisposable
{
    private readonly BilibiliTransport _transport;
    private readonly AccountApi _account;
    private readonly DanmakuApi _danmaku;
    private readonly RoomApi _rooms;
    private readonly LiveVoice _voice;

    public BilibiliClient() : this(null) { }

    internal BilibiliClient(HttpMessageHandler? handler)
    {
        _transport = new BilibiliTransport(handler);
        _account = new AccountApi(_transport);
        _danmaku = new DanmakuApi(_transport, _account);
        _rooms = new RoomApi(_transport);
        _voice = new LiveVoice(handler);
    }

    public string ExportSession() => _account.Current.Export();

    public void ImportSession(string data) => _account.ReplaceSession(LoginSession.Import(data));

    public void ClearSession() => _account.ReplaceSession(new LoginSession());

    public Task<QrLogin> CreateQrAsync(CancellationToken ct) => _account.CreateQrAsync(ct);

    public Task<QrState> PollQrAsync(string key, CancellationToken ct) => _account.PollQrAsync(key, ct);

    public Task<Account?> GetAccountAsync(CancellationToken ct) => _account.GetAccountAsync(ct);

    public Task<Room> GetRoomAsync(long roomId, CancellationToken ct) =>
        _rooms.ResolveAsync(_account.Current, roomId, ct);

    public Task<IReadOnlyDictionary<LiveEventKind, string>> GetRoomStatisticsAsync(long roomId,
        IReadOnlyCollection<LiveEventKind> missing, CancellationToken ct) =>
        RoomStatisticsApi.FetchAsync(_transport, roomId, missing, ct);

    public Task MaintainPresenceAsync(long roomId, long userId, IProgress<string> progress, CancellationToken ct) =>
        MaintainPresenceAsync(roomId, userId, progress, ct, Task.Delay);

    internal Task MaintainPresenceAsync(
        long roomId,
        long userId,
        IProgress<string> progress,
        CancellationToken ct,
        Func<TimeSpan, CancellationToken, Task> delay) =>
        new RoomPresence(_transport, _account, roomId, userId).RunAsync(progress, ct, delay);

    public async Task<RoomPage> SearchRoomsAsync(string keyword, int page, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(keyword);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(page);
        ct.ThrowIfCancellationRequested();

        var session = _account.Current;
        Wbi signer = await _account.GetSignerAsync(session, ct).ConfigureAwait(false);

        if (session != _account.Current) throw new BilibiliException(-101, "账号已切换，请重新搜索。");
        var result = await RoomSearchApi.FetchAsync(_transport, session, signer, keyword.Trim(), page, ct)
            .ConfigureAwait(false);
        ct.ThrowIfCancellationRequested();
        if (session != _account.Current) throw new BilibiliException(-101, "账号已切换，请重新搜索。");
        return result;
    }

    public Task<IReadOnlyList<Room>> GetLiveFollowingsAsync(CancellationToken ct) =>
        _rooms.OnAirAsync(_account.Current, ct);

    public Task<RoomPage> GetFollowingPageAsync(int page, CancellationToken ct) =>
        _rooms.FollowingPageAsync(_account.Current, page, ct);

    public IAsyncEnumerable<IReadOnlyList<Room>> GetFollowingsAsync(CancellationToken ct) =>
        _rooms.PagesAsync(_account.Current, ct);

    public Task<DanmakuConnection> GetDanmakuConnectionAsync(long roomId, CancellationToken ct) =>
        _danmaku.GetDanmakuConnectionAsync(roomId, ct);

    public async Task StreamVoiceAsync(long roomId, Func<Stream, CancellationToken, Task> consumePcm,
        CancellationToken ct, string? ffmpegPath = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(roomId);
        ArgumentNullException.ThrowIfNull(consumePcm);
        ct.ThrowIfCancellationRequested();

        var session = _account.Current;
        JsonElement reply;
        try
        {
            Wbi signer = await _account.GetSignerAsync(session, ct).ConfigureAwait(false);

            var query = LiveVoice.PlayQuery(signer, roomId, LiveLocation);
            reply = await _transport.RequestAsync(session, LiveApi + "/xlive/web-room/v2/index/getRoomPlayInfo?" + query,
                ct, $"https://live.bilibili.com/{roomId}").ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException)
        {
            ct.ThrowIfCancellationRequested();
            throw new BilibiliException(-1, "未能获取直播间语音信息，请检查网络。");
        }
        if (session != _account.Current) throw new BilibiliException(-101, "账号已切换，请重新开启语音转文字。");
        await _voice.StreamAsync(roomId, Field(reply, "data"), consumePcm, ct, ffmpegPath).ConfigureAwait(false);
    }

    public Task<IReadOnlyList<LiveEmoticon>> GetEmoticonsAsync(long roomId, CancellationToken ct) =>
        _danmaku.GetEmoticonsAsync(roomId, ct);

    public Task SendAsync(long roomId, string message, CancellationToken ct) =>
        _danmaku.SendAsync(roomId, message, null, ct);

    public Task SendEmoticonAsync(long roomId, LiveEmoticon emoticon, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(emoticon);
        return _danmaku.SendAsync(roomId, emoticon.Unique, emoticon, ct);
    }

    public void Dispose()
    {
        ClearSession();
        _transport.Dispose();
    }
}
