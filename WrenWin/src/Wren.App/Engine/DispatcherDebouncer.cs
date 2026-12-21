using Microsoft.UI.Dispatching;
using Wren.Core.Time;

namespace Wren.App.Engine;

/// <summary>A debouncer that runs its action on the UI thread.</summary>
public sealed class DispatcherDebouncer : IDebouncer
{
    private readonly DispatcherQueueTimer _timer;
    private Action? _action;

    public DispatcherDebouncer(DispatcherQueue queue)
    {
        _timer = queue.CreateTimer();
        _timer.IsRepeating = false;
        _timer.Tick += (_, _) =>
        {
            var action = _action;
            _action = null;
            action?.Invoke();
        };
    }

    public void Schedule(TimeSpan delay, Action action)
    {
        _action = action;
        _timer.Stop();
        _timer.Interval = delay;
        _timer.Start();
    }

    public void Cancel()
    {
        _timer.Stop();
        _action = null;
    }
}
