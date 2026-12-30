namespace DanmakuLite.Services.Rooms;

internal sealed class MedalSelection(ComposerSession session) : ComposerSection(session)
{
    private readonly MedalCatalog _catalog = new(session.Target.AnchorId);
    private long? _checkedAt;
    private bool _preferRoom;
    private Task? _nextPage;
    private bool _changingAfterPage;

    internal int Revision { get; private set; }
    internal RoomMedals? Current { get; private set; }
    internal IReadOnlyList<OwnedMedal> Visible => _catalog.Visible;
    internal bool HasMore => _catalog.Next != null && Restriction == null;
    internal bool LoadingMore { get; private set; }
    internal bool RetryPage { get; private set; }
    internal bool CanChange => !Busy && _checkedAt != null && Restriction == null;
    internal string Query => _catalog.Query;
    internal string EmptyHint => Visible.Count > 0 || Error != null ? ""
        : Busy ? "正在加载…" : HasMore ? "正在搜索…"
        : string.IsNullOrWhiteSpace(Query) ? "还没有粉丝灯牌" : "没有匹配的灯牌";
    internal string? Restriction
    {
        get
        {
            if (_preferRoom)
            {
                return "已开启优先展示本房灯牌，无法在这里切换";
            }

            if (Current is not { } current)
            {
                return null;
            }

            long anchor = Session.Target.AnchorId;
            long shown = current.DisplayAnchorId > 0 ? current.DisplayAnchorId : _catalog.AnchorOf(current.DisplayId);
            long worn = current.WornAnchorId > 0 ? current.WornAnchorId : _catalog.AnchorOf(current.WornId);
            if (shown == anchor && (worn > 0 && worn != anchor || current.Wearing == false))
            {
                return "本房间优先展示本房灯牌，无法切换";
            }

            return current.Display == null && worn > 0 && worn != anchor
                ? "本房间不展示其他主播的灯牌，无法切换" : null;
        }
    }

    internal string Hint => Restriction ?? (Current?.Display is { } medal
        ? $"本房展示 · {medal.Name} {medal.Level} · 切换灯牌"
        : Current == null ? "查看和切换粉丝灯牌" : "本房未展示灯牌 · 点击佩戴");

    internal string Label(OwnedMedal item)
    {
        string name = string.IsNullOrWhiteSpace(item.AnchorName) ? $"UID {item.AnchorId}" : item.AnchorName;
        return item.AnchorId == Session.Target.AnchorId ? $"本房 · {name}" : name;
    }

    internal void Apply(RoomMedals current)
    {
        if (current == Current)
        {
            return;
        }

        Current = current;
        _catalog.UpdateWorn(_catalog.WornId(current));
        RefreshView();
    }

    protected override async Task ReadAsync(bool refresh)
    {
        _checkedAt = null;
        RetryPage = false;
        _preferRoom = false;
        if (refresh || Current == null)
        {
            Current = await ReadCurrentAsync();
        }
        if (Restriction != null || await CheckPreferenceAsync())
        {
            return;
        }

        MedalPage first = await ReadPageAsync(new MedalCursor());
        OwnedMedal? worn = first.Items.FirstOrDefault(item => item.Worn);
        _catalog.Replace(first);
        if (Current != null)
        {
            // panel 的置前项保留了真实的账号佩戴，房间资料有时只有展示结果。
            Current = Current with
            {
                WornId = worn?.Id ?? 0,
                WornAnchorId = worn?.AnchorId ?? 0,
                Wearing = worn != null
            };
        }
        _checkedAt = Session.Clock.GetTimestamp();
    }

    internal Task LoadMoreAsync()
    {
        if (Busy || Session.Token.IsCancellationRequested || !HasMore || _catalog.Next is not { } cursor)
        {
            return Task.CompletedTask;
        }

        LoadingMore = true;
        _nextPage = RunAsync(async () =>
        {
            try
            {
                RetryPage = true;
                MedalPage page = await ReadPageAsync(cursor);
                _catalog.Append(page);
                RetryPage = false;
            }
            finally
            {
                LoadingMore = false;
            }
        }, saving: false);
        return _nextPage;
    }

    internal void Search(string query)
    {
        if (Query != query)
        {
            _catalog.Search(query);
            RefreshView();
        }
    }

    internal async Task ChangeAsync(OwnedMedal item)
    {
        // 滚动到底时上一批仍可点选。只接收第一次点击，等续载结束后重新检查房间和目标行。
        if (LoadingMore && !_changingAfterPage && _nextPage is { } page)
        {
            _changingAfterPage = true;
            try
            {
                await page;
            }
            finally
            {
                _changingAfterPage = false;
            }
        }

        // 复用的行或旧面板不能把先前的“佩戴”变成“摘下”。
        if (!CanChange || Session.Token.IsCancellationRequested || !_catalog.Contains(item))
        {
            return;
        }

        RetryPage = false;
        await SaveAsync(async () =>
        {
            if (_checkedAt is { } last && Session.Clock.GetElapsedTime(last) >= TimeSpan.FromSeconds(30))
            {
                Current = await ReadCurrentAsync();
                _catalog.UpdateWorn(_catalog.WornId(Current));
                if (!_catalog.Contains(item) || Restriction != null || await CheckPreferenceAsync())
                {
                    return;
                }
                _checkedAt = Session.Clock.GetTimestamp();
            }

            bool wear = !item.Worn;
            await Session.Api.SetMedalAsync(Session.Target, item.Id, wear, Session.Token);
            Session.Token.ThrowIfCancellationRequested();
            Revision++;
            Current = null;
            long expected = wear ? item.Id : 0;
            _catalog.UpdateWorn(expected);
            try
            {
                Current = await ReadCurrentAsync();
            }
            catch (Exception error) when (!Session.Token.IsCancellationRequested && !Feedback.NeedsLogin(error))
            {
                _checkedAt = null;
                throw new BilibiliException(-1, "未能核实本房展示，请刷新灯牌列表。");
            }

            long actual = _catalog.WornId(Current);
            _catalog.UpdateWorn(actual);
            if (Restriction == null)
            {
                if (actual != expected || !wear && Current.WornAnchorId > 0)
                {
                    _checkedAt = null;
                    throw new BilibiliException(-1, "佩戴状态未改变，请刷新灯牌列表。");
                }
                Session.Notify(wear ? $"已佩戴「{item.Badge.Name}」" : $"已摘下「{item.Badge.Name}」");
            }
        });
    }

    private async Task<bool> CheckPreferenceAsync()
    {
        bool preferRoom = await Session.Api.PrefersRoomMedalAsync(Session.Target, Session.Token);
        Session.Token.ThrowIfCancellationRequested();
        _preferRoom = preferRoom;
        return preferRoom;
    }

    private async Task<RoomMedals> ReadCurrentAsync()
    {
        RoomMedals current = await Session.Api.GetRoomMedalsAsync(Session.Target, Session.Token);
        Session.Token.ThrowIfCancellationRequested();
        Revision++;
        return current;
    }

    private async Task<MedalPage> ReadPageAsync(MedalCursor cursor)
    {
        MedalPage page = await Session.Api.GetMedalsAsync(Session.Target, cursor, Session.Token);
        Session.Token.ThrowIfCancellationRequested();
        return page;
    }
}
