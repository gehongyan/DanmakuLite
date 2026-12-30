namespace DanmakuLite.Bilibili.Api;

/// <summary>当前账号的直播间灯牌、发言样式和点赞操作。</summary>
public interface IComposerApi
{
    /// <summary>读取登录账号的一批灯牌，不预取后续页。</summary>
    Task<MedalPage> GetMedalsAsync(ComposerTarget target, MedalCursor cursor, CancellationToken ct);

    /// <summary>查询登录账号在本房间是否优先展示本房灯牌。</summary>
    Task<bool> PrefersRoomMedalAsync(ComposerTarget target, CancellationToken ct);

    /// <summary>查询房间最终展示的灯牌，不触发进场。</summary>
    Task<RoomMedals> GetRoomMedalsAsync(ComposerTarget target, CancellationToken ct);

    /// <summary>在账号上佩戴或摘下指定的灯牌。</summary>
    Task SetMedalAsync(ComposerTarget target, long medalId, bool wear, CancellationToken ct);

    /// <summary>读取当前房间的可选颜色和位置。</summary>
    Task<DanmakuOptions> GetOptionsAsync(ComposerTarget target, CancellationToken ct);

    /// <summary>设置本房间的弹幕颜色。</summary>
    Task SetColorAsync(ComposerTarget target, int color, CancellationToken ct);

    /// <summary>设置本房间的弹幕位置。</summary>
    Task SetModeAsync(ComposerTarget target, int mode, CancellationToken ct);

    /// <summary>获取房间点赞权限和频率限制。</summary>
    Task<LikePolicy> GetLikePolicyAsync(ComposerTarget target, CancellationToken ct);

    /// <summary>提交本次由用户实际点击的点赞次数。</summary>
    Task LikeAsync(ComposerTarget target, int clicks, CancellationToken ct);
}
