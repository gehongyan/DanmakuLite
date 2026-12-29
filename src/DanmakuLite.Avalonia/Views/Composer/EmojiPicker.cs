using Avalonia.Controls.Primitives;
using DanmakuLite.Desktop.Shell;

namespace DanmakuLite.Desktop.Views.Composer;

internal sealed class EmojiPicker
{
    private readonly ClientContext _context;
    private readonly Flyout _flyout;
    private readonly EmojiCatalog _catalog;
    private CancellationTokenSource? _request;
    private long _room;
    private bool _loaded;

    internal event Action<LiveEmoticon>? Selected;
    internal event Action? Expired;

    internal EmojiPicker(ClientContext context)
    {
        _context = context;
        _catalog = new EmojiCatalog(context.Images);
        _flyout = new Flyout
        {
            Content = _catalog,
            Placement = PlacementMode.Top,
            VerticalOffset = -4,
            FlyoutPresenterClasses = { "emoji" }
        };
        _catalog.Selected += item =>
        {
            Close();
            Selected?.Invoke(item);
        };
        _catalog.Reload += () => _ = LoadAsync();
        _flyout.Closed += (_, _) => Cancel();
    }

    internal void Close()
    {
        Cancel();
        _flyout.Hide();
    }

    internal void Reset(long room)
    {
        Close();
        _room = room;
        _loaded = false;
        _catalog.Reset();
    }

    private void Cancel()
    {
        CancellationTokenSource? old = _request;
        _request = null;
        old?.Cancel();
    }

    internal Task OpenAsync(Control source)
    {
        if (_flyout.IsOpen)
        {
            Close();
            return Task.CompletedTask;
        }
        _flyout.ShowAt(source);
        Motion.FadeIn(_catalog);
        return _loaded ? Task.CompletedTask : LoadAsync();
    }

    private async Task LoadAsync()
    {
        if (_request != null || !_flyout.IsOpen)
        {
            return;
        }

        _loaded = false;
        _catalog.Reset(forgetSelection: false);
        using CancellationTokenSource request = CancellationTokenSource.CreateLinkedTokenSource(_context.Lifetime);
        _request = request;
        try
        {
            IReadOnlyList<LiveEmoticon> items = _context.Client is { } client
                ? await client.GetEmoticonsAsync(_room, request.Token)
                : [new LiveEmoticon("演示", "[鼓掌]", "demo", null)];
            if (_request == request)
            {
                _catalog.ShowItems(items);
                _loaded = true;
            }
        }
        catch (Exception error)
        {
            if (_request != request)
            {
                return;
            }
            _catalog.ShowStatus(Feedback.Describe(error));
            if (Feedback.NeedsLogin(error))
            {
                Close();
                Expired?.Invoke();
            }
        }
        finally
        {
            if (_request == request)
            {
                _request = null;
            }
        }
    }
}
