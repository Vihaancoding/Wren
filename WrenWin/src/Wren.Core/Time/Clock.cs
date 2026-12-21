namespace Wren.Core.Time;

/// <summary>All time in the app goes through this, so every timer rule can be tested instantly.</summary>
public interface IClock
{
    DateTimeOffset Now { get; }
}

public sealed class SystemClock : IClock
{
    public static readonly SystemClock Instance = new();
    public DateTimeOffset Now => DateTimeOffset.UtcNow;
}

/// <summary>
/// Runs an action once after a delay; scheduling again replaces the pending run. The UI layer
/// supplies a dispatcher-queue implementation; tests use <see cref="ManualScheduler"/>.
/// </summary>
public interface IDebouncer
{
    void Schedule(TimeSpan delay, Action action);
    void Cancel();
}

/// <summary>Deterministic clock + debouncer for tests and headless use.</summary>
public sealed class ManualScheduler : IClock, IDebouncer
{
    private (DateTimeOffset due, Action action)? _pending;

    public ManualScheduler(DateTimeOffset start) => Now = start;

    public DateTimeOffset Now { get; private set; }

    public bool HasPending => _pending is not null;

    public void Schedule(TimeSpan delay, Action action) => _pending = (Now + delay, action);

    public void Cancel() => _pending = null;

    /// <summary>Moves time forward and runs the pending action if it became due.</summary>
    public void Advance(TimeSpan by)
    {
        Now += by;
        if (_pending is { } p && p.due <= Now)
        {
            _pending = null;
            p.action();
        }
    }
}

/// <summary>Thread-pool debouncer for code without a UI dispatcher.</summary>
public sealed class TimerDebouncer : IDebouncer, IDisposable
{
    private readonly Lock _gate = new();
    private Timer? _timer;

    public void Schedule(TimeSpan delay, Action action)
    {
        lock (_gate)
        {
            _timer?.Dispose();
            _timer = new Timer(_ => action(), null, delay, Timeout.InfiniteTimeSpan);
        }
    }

    public void Cancel()
    {
        lock (_gate)
        {
            _timer?.Dispose();
            _timer = null;
        }
    }

    public void Dispose() => Cancel();
}
