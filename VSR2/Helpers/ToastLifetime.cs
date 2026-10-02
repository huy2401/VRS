using System;
using System.Threading;
using System.Threading.Tasks;

namespace VSR.Helpers;

// Owned by a window and called on its UI thread. Each new toast replaces the old deadline.
internal sealed class ToastLifetime : IDisposable
{
    private readonly Func<TimeSpan, CancellationToken, Task> _delay;
    private CancellationTokenSource? _current;

    public ToastLifetime(Func<TimeSpan, CancellationToken, Task>? delay = null) => _delay = delay ?? Task.Delay;

    public async Task RestartAsync(TimeSpan duration, Action hide)
    {
        Dispose();
        var pending = new CancellationTokenSource();
        _current = pending;
        try
        {
            await _delay(duration, pending.Token);
            if (ReferenceEquals(_current, pending) && !pending.IsCancellationRequested) hide();
        }
        catch (OperationCanceledException) when (pending.IsCancellationRequested) { }
        finally
        {
            if (ReferenceEquals(_current, pending)) _current = null;
            pending.Dispose();
        }
    }

    public void Dispose()
    {
        var pending = _current;
        _current = null;
        pending?.Cancel();
    }
}
