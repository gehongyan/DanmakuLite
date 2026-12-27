using DanmakuLite.Bilibili.Rooms;
using DanmakuLite.Models;

namespace DanmakuLite.ViewModels.Rooms;

// 同一查询只有一个在途请求，离开页面、切换账号或输入新关键词时取消旧请求。
internal sealed class RoomBrowser
{
    private RoomListing _following = new();
    private RoomListing? _listing;
    private AppSettings _settings = new();
    private CancellationTokenSource? _loading;
    private IRoomDirectory? _client;
    private long _current;
    private long _owner;
    private DateTime _lastRefresh;

    internal TimeSpan SearchDelay { get; set; } = TimeSpan.FromMilliseconds(350);
    internal TimeSpan FollowingDelay { get; set; } = TimeSpan.FromMilliseconds(300);
    internal bool Guest { get; private set; }
    internal string? Hint { get; private set; }
    internal RoomListing? Listing => _listing;
    internal bool Loading => _loading != null;
    internal bool SignedIn => _owner != 0;
    internal bool HasMore => _listing is { HasMore: true, NextPage: > 1 } && !(Loading && _listing.NeedsMoreLive);

    internal event Action? Changed;
    internal event Action<string, bool>? Failed;
    internal event Action? SessionExpired;

    internal void Open(IRoomDirectory client, AppSettings settings, Account? account, long current)
    {
        StopLoading();
        _client = client;
        _settings = settings;
        _current = current;
        long owner = account?.UserId ?? 0;
        if (_owner != owner || DateTime.UtcNow - _lastRefresh > TimeSpan.FromMinutes(1))
        {
            _following = new();
        }

        _owner = owner;
    }

    internal void StopLoading()
    {
        CancellationTokenSource? request = _loading;
        _loading = null;
        request?.Cancel();
    }

    internal void Reset()
    {
        StopLoading();
        _client = null;
        _listing = null;
        _following = new();
        _owner = 0;
        _lastRefresh = default;
        Guest = true;
        Hint = null;
    }

    internal void ToggleFavorite(long roomId)
    {
        if (!_settings.Stars.Add(roomId))
        {
            _settings.Stars.Remove(roomId);
        }

        _listing?.Update(_settings, _current);
    }

    internal long? Resolve(string text) => RoomSearch.TryParseRoom(text, out long roomId)
        ? roomId : _listing is { IsSearch: true, Items.Count: > 0 } ? _listing.Items[0].Room.RoomId : null;

    internal void Find(string text, bool refresh = false)
    {
        StopLoading();
        string term = text.Trim();
        Guest = term.Length == 0 && !SignedIn;
        _listing = null;
        Hint = null;
        if (!Guest)
        {
            if (term.Length == 0)
            {
                if (refresh)
                {
                    _following = new();
                }

                _listing = _following;
                _listing.Update(_settings, _current);
            }
            else if (RoomSearch.TryParseRoom(term, out long roomId))
            {
                Hint = $"按 Enter 进入房间 {roomId}";
            }
            else if (term.Contains("://") || term.StartsWith("live.bilibili.com/", StringComparison.OrdinalIgnoreCase))
            {
                Hint = "请输入有效的直播间链接";
            }
            else
            {
                _listing = new RoomListing(term);
            }
        }

        if (_listing is { NextPage: 1 } or { NeedsMoreLive: true })
        {
            _ = LoadPageAsync(delay: _listing.IsSearch && !refresh);
        }
        else
        {
            Changed?.Invoke();
        }
    }

    internal async Task LoadPageAsync(bool delay = false)
    {
        if (Loading || _client is not { } client || _listing is not { HasMore: true } listing)
        {
            return;
        }
        if (listing.RevealOffline(_settings, _current))
        {
            Changed?.Invoke();
            return;
        }
        using CancellationTokenSource loading = _loading = new CancellationTokenSource();
        CancellationToken ct = loading.Token;
        Changed?.Invoke();
        try
        {
            if (delay)
            {
                await Task.Delay(SearchDelay, ct);
            }

            while (true)
            {
                RoomPage page = listing.IsSearch
                    ? await client.SearchRoomsAsync(listing.Keyword, listing.NextPage, ct)
                    : await client.GetFollowingPageAsync(listing.NextPage, ct);
                if (ct.IsCancellationRequested)
                {
                    return;
                }

                if (!listing.IsSearch && listing.NextPage == 1)
                {
                    _lastRefresh = DateTime.UtcNow;
                }

                listing.Append(page, _settings, _current);
                if (!listing.NeedsMoreLive)
                {
                    break;
                }

                Changed?.Invoke();
                await Task.Delay(FollowingDelay, ct);
            }
        }
        catch (Exception e)
        {
            if (ct.IsCancellationRequested)
            {
                return;
            }

            if (_owner != 0 && Feedback.NeedsLogin(e))
            {
                SessionExpired?.Invoke();
            }
            else if (_owner == 0 && e is BilibiliException { Code: -352 })
            {
                Failed?.Invoke("B 站限制了本次游客搜索，登录后可重试，也可以直接输入房间号。", true);
            }
            else
            {
                Failed?.Invoke(Feedback.Describe(e), Feedback.NeedsLogin(e));
            }
        }
        finally
        {
            if (_loading == loading)
            {
                _loading = null;
                Changed?.Invoke();
            }
        }
    }
}
