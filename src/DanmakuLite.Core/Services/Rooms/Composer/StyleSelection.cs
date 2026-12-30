namespace DanmakuLite.Services.Rooms;

internal sealed class StyleSelection(ComposerSession session) : ComposerSection(session)
{
    private int _colorVersion;
    private int _modeVersion;

    internal DanmakuStyle Current { get; private set; } = DanmakuStyle.Default;
    internal DanmakuOptions? Options { get; private set; }
    internal string Hint
    {
        get
        {
            string mode = Current.Mode switch { 4 => "底部", 5 => "顶部", _ => "滚动" };
            return $"弹幕样式 · {mode} · #{Current.Color:X6}";
        }
    }

    internal Action<DanmakuStyle> ObserveProfile()
    {
        int color = _colorVersion;
        int mode = _modeVersion;
        return style => Apply(new DanmakuStyle(
            color == _colorVersion ? style.Color : Current.Color,
            mode == _modeVersion ? style.Mode : Current.Mode));
    }

    internal void Apply(DanmakuStyle style)
    {
        if (Current != style)
        {
            Current = style;
            RefreshView();
        }
    }

    protected override async Task ReadAsync(bool refresh)
    {
        DanmakuOptions options = await Session.Api.GetOptionsAsync(Session.Target, Session.Token);
        Session.Token.ThrowIfCancellationRequested();
        Options = options;
    }

    internal Task SetModeAsync(int mode)
    {
        if (mode == Current.Mode || Options?.Modes.Any(option => option.Value == mode && option.Enabled) != true)
        {
            return Task.CompletedTask;
        }

        return SaveAsync(async () =>
        {
            await Session.Api.SetModeAsync(Session.Target, mode, Session.Token);
            Session.Token.ThrowIfCancellationRequested();
            _modeVersion++;
            Current = new DanmakuStyle(Current.Color, mode);
        });
    }

    internal Task SetColorAsync(int color)
    {
        if (color == Current.Color || Options?.Colors.Any(option => option.Value == color && option.Enabled) != true)
        {
            return Task.CompletedTask;
        }

        return SaveAsync(async () =>
        {
            await Session.Api.SetColorAsync(Session.Target, color, Session.Token);
            Session.Token.ThrowIfCancellationRequested();
            _colorVersion++;
            Current = new DanmakuStyle(color, Current.Mode);
        });
    }
}
