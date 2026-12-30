namespace DanmakuLite.Bilibili.Api;

/// <summary>直播间点赞按钮的可用性、冷却时间和提交规则。</summary>
/// <param name="Blocked">房间是否禁止点赞。</param>
/// <param name="Cooldown">两次有效点击的最短间隔。</param>
/// <param name="ReportAfter">从第一次点击开始等待的上报时长。</param>
/// <param name="BatchSize">达到该次数时提前提交。</param>
public sealed record LikePolicy(bool Blocked, TimeSpan Cooldown, TimeSpan ReportAfter, int BatchSize);
