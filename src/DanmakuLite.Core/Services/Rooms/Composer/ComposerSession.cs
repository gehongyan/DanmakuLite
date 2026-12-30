namespace DanmakuLite.Services.Rooms;

// 由窗口线程持有。账号或房间变化时整体丢弃，不将任何账号权益写入本地设置。
internal sealed class ComposerSession : IDisposable
{
    private readonly CancellationTokenSource _lifetime = new();
    private readonly Action _expired;

    internal ComposerSession(IComposerApi api, ComposerTarget target, Action<string> notify, Action expired,
        TimeProvider? clock = null)
    {
        Api = api;
        Target = target;
        Notify = notify;
        _expired = expired;
        Clock = clock ?? TimeProvider.System;
        Token = _lifetime.Token;
        Medals = new MedalSelection(this);
        Styles = new StyleSelection(this);
        Likes = new RoomLikes(this);
    }

    internal IComposerApi Api { get; }
    internal ComposerTarget Target { get; }
    internal TimeProvider Clock { get; }
    internal CancellationToken Token { get; }
    internal Action<string> Notify { get; }
    internal MedalSelection Medals { get; }
    internal StyleSelection Styles { get; }
    internal RoomLikes Likes { get; }
    internal bool Saving => Medals.Saving || Styles.Saving;

    // 进房和长度预取都可能晚于用户的选择返回。只更新请求开始后未被修改的字段。
    internal Action<ComposerProfile> ObserveProfile()
    {
        int medals = Medals.Revision;
        Action<DanmakuStyle> applyStyle = Styles.ObserveProfile();
        return profile =>
        {
            if (Token.IsCancellationRequested)
            {
                return;
            }

            if (profile.Medals != null && medals == Medals.Revision && !Medals.Saving)
            {
                Medals.Apply(profile.Medals);
            }
            if (profile.Style != null)
            {
                applyStyle(profile.Style);
            }
        };
    }

    internal void ReportError(Exception error)
    {
        if (Token.IsCancellationRequested)
        {
            return;
        }

        if (Feedback.NeedsLogin(error))
        {
            _expired();
            Notify("登录已失效，请重新扫码");
            return;
        }

        Notify(Feedback.Describe(error));
    }

    public void Dispose()
    {
        if (!Token.IsCancellationRequested)
        {
            _lifetime.Cancel();
            _lifetime.Dispose();
        }
    }
}
