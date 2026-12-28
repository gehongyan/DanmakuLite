using System.Diagnostics;
using System.Windows.Threading;

namespace RenderLab.WpfApp.Scrolling;

// 从线程池定期向 UI 投递一个输入优先级的空操作，队列中最多留一个。
internal sealed class InputDelayProbe : IDisposable
{
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;
    private readonly Action _record;
    private readonly Timer _timer;
    private long _posted;
    private int _pending;
    private volatile bool _stopped;

    internal List<double> Samples { get; } = new(512);

    internal InputDelayProbe()
    {
        _record = Record;
        _timer = new Timer(Post, null, 17, 29);
    }

    private void Post(object? state)
    {
        if (_stopped || Interlocked.Exchange(ref _pending, 1) != 0)
        {
            return;
        }
        _posted = Stopwatch.GetTimestamp();
        _dispatcher.InvokeAsync(_record, DispatcherPriority.Input);
    }

    private void Record()
    {
        if (!_stopped)
        {
            Samples.Add(Math.Round(Stopwatch.GetElapsedTime(_posted).TotalMilliseconds, 3));
        }
        Volatile.Write(ref _pending, 0);
    }

    public void Dispose()
    {
        _stopped = true;
        _timer.Dispose();
    }
}
