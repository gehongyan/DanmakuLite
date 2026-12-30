using DanmakuLite.Services.Rooms;

namespace DanmakuLite.Presentation;

// 每个弹窗只持有对应的服务。关闭只取消尚未开始的搜索，不打断用户已提交的操作。
internal sealed class ComposerPanelModel(ComposerSection section)
{
    internal const string SearchHint = "搜索灯牌或主播昵称";
    private const int SearchRows = 8;
    private CancellationTokenSource? _delay;
    private bool _open;

    internal string Title => section is MedalSelection ? "粉丝灯牌" : "弹幕样式";
    internal bool Busy => section.Busy;
    internal string Activity => section.Busy ? section.Saving ? "保存中…" : "加载中…" : "";
    internal bool Failed => section.Error != null;
    internal string Status => section.Error ?? (section as MedalSelection)?.Restriction ?? "";
    internal event Action? Changed;

    internal void Open()
    {
        if (!_open)
        {
            _open = true;
            section.Changed += Refresh;
            _ = section.LoadAsync();
            Refresh();
        }
    }

    internal void Reload()
    {
        if (section is MedalSelection { HasMore: true, RetryPage: true, Error: not null } medals)
        {
            _ = medals.LoadMoreAsync();
            return;
        }
        _ = section.LoadAsync(refresh: true);
    }

    internal void Close()
    {
        _open = false;
        section.Changed -= Refresh;
        _delay?.Cancel();
        _delay = null;
    }

    internal void Scrolled(double remaining)
    {
        if (_open && !Busy && !Failed && remaining <= 100 && section is MedalSelection { HasMore: true } medals)
        {
            _ = medals.LoadMoreAsync();
        }
    }

    private void Refresh()
    {
        _delay?.Cancel();
        _delay = null;
        Changed?.Invoke();
        if (_open && !Busy && !Failed && section is MedalSelection { HasMore: true } medals
            && !string.IsNullOrWhiteSpace(medals.Query) && medals.Visible.Count < SearchRows)
        {
            _ = ContinueSearchAsync(medals);
        }
    }

    // 搜索只补齐当前视口。若前几批没有匹配，依次查到命中或末尾，输入变化或关闭后立即停止续取。
    private async Task ContinueSearchAsync(MedalSelection medals)
    {
        using CancellationTokenSource delay = new();
        _delay = delay;
        try
        {
            await Task.Delay(TimeSpan.FromMilliseconds(320), delay.Token);
            if (_delay == delay && _open)
            {
                _delay = null;
                await medals.LoadMoreAsync();
            }
        }
        catch (OperationCanceledException) when (delay.IsCancellationRequested)
        {
        }
    }

    internal static string Hint(DanmakuOption item, bool current) =>
        item.Name + (current ? " · 使用中" : "") + (item.Enabled ? "" : " · 当前账号在本房间尚未解锁");

    internal static bool DarkInk(int color)
    {
        int red = color >> 16;
        int green = (color >> 8) & 255;
        int blue = color & 255;
        return red * 299 + green * 587 + blue * 114 >= 145000;
    }
}
