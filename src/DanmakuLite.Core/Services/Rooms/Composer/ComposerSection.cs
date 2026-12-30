namespace DanmakuLite.Services.Rooms;

internal abstract class ComposerSection(ComposerSession session)
{
    private long? _loaded;
    private long? _lastRead;

    protected ComposerSession Session { get; } = session;
    internal event Action? Changed;
    internal bool Busy { get; private set; }
    internal bool Saving { get; private set; }
    internal string? Error { get; private set; }

    protected void RefreshView() => Changed?.Invoke();

    internal Task LoadAsync(bool refresh = false)
    {
        TimeProvider clock = Session.Clock;
        if (Busy || Session.Token.IsCancellationRequested
            || _lastRead is { } last && clock.GetElapsedTime(last) < TimeSpan.FromSeconds(1)
            || !refresh && _loaded is { } loaded && clock.GetElapsedTime(loaded) < TimeSpan.FromSeconds(30))
        {
            return Task.CompletedTask;
        }

        _lastRead = clock.GetTimestamp();
        return RunAsync(async () =>
        {
            await ReadAsync(refresh || _loaded != null);
            _loaded = clock.GetTimestamp();
        }, saving: false);
    }

    protected abstract Task ReadAsync(bool refresh);

    protected Task SaveAsync(Func<Task> save) => RunAsync(save, saving: true);

    protected async Task RunAsync(Func<Task> execute, bool saving)
    {
        if (Busy || Session.Token.IsCancellationRequested)
        {
            return;
        }

        Busy = true;
        Saving = saving;
        Error = null;
        RefreshView();
        try
        {
            await execute();
        }
        catch (Exception error)
        {
            if (Session.Token.IsCancellationRequested)
            {
                return;
            }

            _loaded = null;
            Error = Feedback.Describe(error);
            if (saving || Feedback.NeedsLogin(error))
            {
                Session.ReportError(error);
            }
        }
        finally
        {
            Busy = false;
            Saving = false;
            if (!Session.Token.IsCancellationRequested)
            {
                RefreshView();
            }
        }
    }
}
