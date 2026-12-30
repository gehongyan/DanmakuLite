using System.Text.Json;
using DanmakuLite.Bilibili.Audio;
using DanmakuLite.Bilibili.Authentication;
using DanmakuLite.Bilibili.Messages;
using DanmakuLite.Bilibili.Protocol;
using static DanmakuLite.Bilibili.Api.ApiFields;
using static DanmakuLite.Bilibili.Api.BilibiliTransport;

namespace DanmakuLite.Bilibili.Api;

/// <summary>管理单个用户会话，提供登录、选房、发言、观看上报和直播音频接口。</summary>
public sealed class BilibiliClient : IRoomDirectory, IRoomRankSource, IDisposable
{
    private readonly BilibiliTransport _transport;
    private readonly AccountApi _account;
    private readonly DanmakuApi _danmaku;
    private readonly ComposerApi _composer;
    private readonly RoomApi _rooms;
    private readonly RoomRankApi _ranks;
    private readonly LiveVoice _voice;

    /// <summary>创建未登录的直播客户端。</summary>
    public BilibiliClient() : this(null) { }

    internal BilibiliClient(HttpMessageHandler? handler, TimeProvider? timeProvider = null)
    {
        _transport = new BilibiliTransport(handler);
        timeProvider ??= TimeProvider.System;
        _account = new AccountApi(_transport, timeProvider);
        _composer = new ComposerApi(_transport, _account, timeProvider);
        _danmaku = new DanmakuApi(_transport, _account);
        _rooms = new RoomApi(_transport);
        _ranks = new RoomRankApi(_transport, _account);
        _voice = new LiveVoice(handler);
    }

    /// <summary>提供粉丝灯牌、弹幕样式和手动点赞功能。</summary>
    public IComposerApi Composer => _composer;

    /// <summary>导出当前登录状态，调用方须对保存的数据进行保护。</summary>
    /// <returns>包含会话凭据的序列化文本。</returns>
    public string ExportSession() => _account.Current.Export();

    /// <summary>恢复已保存的会话，并使旧会话关联的数据失效。</summary>
    /// <param name="data">由此客户端导出的会话文本。</param>
    public void ImportSession(string data) => _account.ReplaceSession(LoginSession.Import(data));

    /// <summary>清除当前账号和关联的缓存，切换到未登录会话。</summary>
    public void ClearSession() => _account.ReplaceSession(new LoginSession());

    /// <summary>申请登录二维码。</summary>
    /// <param name="ct">用于取消本次操作的令牌。</param>
    /// <returns>用于生成二维码和后续轮询的临时信息。</returns>
    public Task<QrLogin> CreateQrAsync(CancellationToken ct) => _account.CreateQrAsync(ct);

    /// <summary>查询扫码结果，确认登录后更新当前会话。</summary>
    /// <param name="key">本次二维码轮询键。</param>
    /// <param name="ct">用于取消本次操作的令牌。</param>
    /// <returns>扫码进度。</returns>
    public Task<QrState> PollQrAsync(string key, CancellationToken ct) => _account.PollQrAsync(key, ct);

    /// <summary>获取当前会话关联的用户。</summary>
    /// <param name="ct">用于取消本次操作的令牌。</param>
    /// <returns>登录账号，未登录时为空。</returns>
    public Task<Account?> GetAccountAsync(CancellationToken ct) => _account.GetAccountAsync(ct);

    /// <summary>解析直播间编号，获取最新的房间与主播信息。</summary>
    /// <param name="roomId">直播间编号。</param>
    /// <param name="ct">用于取消本次操作的令牌。</param>
    /// <returns>包含实际房间号的直播间信息。</returns>
    public Task<Room> GetRoomAsync(long roomId, CancellationToken ct) =>
        _rooms.ResolveAsync(_account.Current, roomId, ct);

    /// <inheritdoc/>
    public Task<RoomRankPage> GetRoomRankAsync(
        long roomId,
        long anchorId,
        RoomRankKind kind,
        int page,
        CancellationToken ct) => _ranks.FetchAsync(roomId, anchorId, kind, page, ct);

    /// <summary>查询需要从接口补齐的初始统计。</summary>
    /// <param name="roomId">直播间编号。</param>
    /// <param name="missing">当前缺失的统计类型。</param>
    /// <param name="ct">用于取消本次操作的令牌。</param>
    /// <returns>可以获取的统计项及其显示文本。</returns>
    public Task<IReadOnlyDictionary<LiveEventKind, string>> GetRoomStatisticsAsync(long roomId,
        IReadOnlyCollection<LiveEventKind> missing, CancellationToken ct) =>
        RoomStatisticsApi.FetchAsync(_transport, roomId, missing, ct,
            policy => _composer.RememberPolicy(roomId, policy));

    /// <summary>读取当前账号在指定房间的文字弹幕长度上限，不上报观看状态。</summary>
    /// <param name="roomId">直播间的正式房号。</param>
    /// <param name="userId">实际发送弹幕的账号编号。</param>
    /// <param name="ct">用于取消本次查询的令牌。</param>
    /// <returns>按平台规则计算的长度单位上限，服务端未提供有效值时为空。</returns>
    public async Task<int?> GetDanmakuLimitAsync(long roomId, long userId, CancellationToken ct) =>
        (await GetComposerProfileAsync(roomId, userId, ct).ConfigureAwait(false)).Length;

    /// <summary>一次读取房间的弹幕上限、发言样式与灯牌，不触发进场。</summary>
    public Task<ComposerProfile> GetComposerProfileAsync(long roomId, long userId, CancellationToken ct) =>
        RoomUserInfo.ReadProfileAsync(_transport, _account, _account.Current, roomId, userId, ct);

    /// <summary>以当前账号向指定直播间上报观看状态。</summary>
    /// <param name="roomId">直播间编号。</param>
    /// <param name="userId">发起请求时的登录用户编号。</param>
    /// <param name="progress">上报结果和连接状态。</param>
    /// <param name="ct">用于取消本次操作的令牌。</param>
    /// <returns>持续运行至取消或上报结束的任务。</returns>
    public Task MaintainPresenceAsync(long roomId, long userId, IProgress<string> progress, CancellationToken ct) =>
        MaintainPresenceAsync(roomId, userId, progress, Task.Delay, ct);

    /// <summary>上报观看状态，并复用进房响应取得文字弹幕上限。</summary>
    /// <param name="roomId">直播间的正式房号。</param>
    /// <param name="userId">登录用户编号。</param>
    /// <param name="progress">上报结果和连接状态。</param>
    /// <param name="limit">进房初始化返回的发言上限。</param>
    /// <param name="ct">用于取消本次操作的令牌。</param>
    /// <returns>持续运行至取消或上报结束的任务。</returns>
    public Task MaintainPresenceAsync(
        long roomId,
        long userId,
        IProgress<string> progress,
        IProgress<int?> limit,
        CancellationToken ct) =>
        MaintainPresenceAsync(roomId, userId, progress, Task.Delay, ct, limit);

    internal Task MaintainPresenceAsync(
        long roomId,
        long userId,
        IProgress<string> progress,
        Func<TimeSpan, CancellationToken, Task> delay,
        CancellationToken ct,
        IProgress<int?>? limit = null) =>
        new RoomPresence(_transport, _account, roomId, userId, info => limit?.Report(info.Length))
            .RunAsync(progress, delay, ct);

    /// <summary>上报观看状态，复用进房响应初始化本房间的发送框。</summary>
    public Task MaintainPresenceWithProfileAsync(long roomId, long userId, IProgress<string> progress,
        IProgress<ComposerProfile> profile, CancellationToken ct) =>
        new RoomPresence(_transport, _account, roomId, userId, profile.Report)
            .RunAsync(progress, Task.Delay, ct);

    /// <inheritdoc/>
    public async Task<RoomPage> SearchRoomsAsync(string keyword, int page, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(keyword);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(page);
        ct.ThrowIfCancellationRequested();

        LoginSession session = _account.Current;
        Wbi signer = await _account.GetSignerAsync(session, ct).ConfigureAwait(false);

        if (session != _account.Current)
        {
            throw new BilibiliException(-101, "账号已切换，请重新搜索。");
        }

        RoomPage result = await RoomSearchApi.FetchAsync(_transport, session, signer, keyword.Trim(), page, ct)
            .ConfigureAwait(false);
        ct.ThrowIfCancellationRequested();
        if (session != _account.Current)
        {
            throw new BilibiliException(-101, "账号已切换，请重新搜索。");
        }

        return result;
    }

    /// <summary>获取关注列表中开播的房间。</summary>
    /// <param name="ct">用于取消本次操作的令牌。</param>
    /// <returns>当前接口提供的在播列表。</returns>
    public Task<IReadOnlyList<Room>> GetLiveFollowingsAsync(CancellationToken ct) =>
        _rooms.OnAirAsync(_account.Current, ct);

    /// <inheritdoc/>
    public Task<RoomPage> GetFollowingPageAsync(int page, CancellationToken ct) =>
        _rooms.FollowingPageAsync(_account.Current, page, ct);

    /// <summary>按页枚举关注的直播间。</summary>
    /// <param name="ct">用于取消本次操作的令牌。</param>
    /// <returns>每次迭代返回的一页房间。</returns>
    public IAsyncEnumerable<IReadOnlyList<Room>> GetFollowingsAsync(CancellationToken ct) =>
        _rooms.PagesAsync(_account.Current, ct);

    /// <summary>申请当前房间的弹幕连接凭据。</summary>
    /// <param name="roomId">直播间编号。</param>
    /// <param name="ct">用于取消本次操作的令牌。</param>
    /// <returns>本次连接需要的服务器、用户信息和票据。</returns>
    public Task<DanmakuConnection> GetDanmakuConnectionAsync(long roomId, CancellationToken ct) =>
        _danmaku.GetDanmakuConnectionAsync(roomId, ct);

    /// <summary>持续解码直播间音频，供离线语音识别消费。</summary>
    /// <param name="roomId">直播间编号。</param>
    /// <param name="consumePcm">处理 PCM 音频流的异步回调。</param>
    /// <param name="ct">用于取消本次操作的令牌。</param>
    /// <param name="ffmpegPath">手动指定的 FFmpeg 路径，留空时自动查找。</param>
    /// <returns>解码与消费结束时完成的任务。</returns>
    public async Task StreamVoiceAsync(long roomId, Func<Stream, CancellationToken, Task> consumePcm,
        CancellationToken ct, string? ffmpegPath = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(roomId);
        ArgumentNullException.ThrowIfNull(consumePcm);
        ct.ThrowIfCancellationRequested();

        LoginSession session = _account.Current;
        JsonElement reply;
        try
        {
            Wbi signer = await _account.GetSignerAsync(session, ct).ConfigureAwait(false);

            string query = LiveVoice.PlayQuery(signer, roomId, LiveLocation);
            reply = await _transport.RequestAsync(
                session,
                LiveApi + "/xlive/web-room/v2/index/getRoomPlayInfo?" + query,
                ct, $"https://live.bilibili.com/{roomId}").ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException)
        {
            ct.ThrowIfCancellationRequested();
            throw new BilibiliException(-1, "未能获取直播间语音信息，请检查网络。");
        }
        if (session != _account.Current)
        {
            throw new BilibiliException(-101, "账号已切换，请重新开启语音转文字。");
        }

        await _voice.StreamAsync(roomId, Field(reply, "data"), consumePcm, ffmpegPath, ct).ConfigureAwait(false);
    }

    /// <summary>获取当前账号在该房间有权发送的表情。</summary>
    /// <param name="roomId">直播间编号。</param>
    /// <param name="ct">用于取消本次操作的令牌。</param>
    /// <returns>可发送的直播表情列表。</returns>
    public Task<IReadOnlyList<LiveEmoticon>> GetEmoticonsAsync(long roomId, CancellationToken ct) =>
        _danmaku.GetEmoticonsAsync(roomId, ct);

    /// <summary>发送文字弹幕。</summary>
    /// <param name="roomId">直播间编号。</param>
    /// <param name="message">要发送的文字。</param>
    /// <param name="ct">用于取消本次操作的令牌。</param>
    /// <returns>发送完成时结束的任务。</returns>
    public Task SendAsync(long roomId, string message, CancellationToken ct) =>
        SendAsync(roomId, message, DanmakuStyle.Default, ct);

    /// <summary>用指定的颜色和位置发送文字弹幕。</summary>
    public Task SendAsync(long roomId, string message, DanmakuStyle style, CancellationToken ct) =>
        _danmaku.SendAsync(roomId, message, null, style, ct);

    /// <summary>发送当前会话在该房间取得的独立表情弹幕。</summary>
    /// <param name="roomId">直播间编号。</param>
    /// <param name="emoticon">已解锁的直播表情。</param>
    /// <param name="ct">用于取消本次操作的令牌。</param>
    /// <returns>发送完成时结束的任务。</returns>
    public Task SendEmoticonAsync(long roomId, LiveEmoticon emoticon, CancellationToken ct) =>
        SendEmoticonAsync(roomId, emoticon, DanmakuStyle.Default, ct);

    /// <summary>用指定的颜色和位置发送本房间的表情弹幕。</summary>
    public Task SendEmoticonAsync(long roomId, LiveEmoticon emoticon, DanmakuStyle style, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(emoticon);
        return _danmaku.SendAsync(roomId, emoticon.Unique, emoticon, style, ct);
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        ClearSession();
        _transport.Dispose();
    }
}
