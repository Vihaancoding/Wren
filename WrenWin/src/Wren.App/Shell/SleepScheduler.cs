using Microsoft.UI.Dispatching;
using Wren.Core.State;

namespace Wren.App.Shell;

/// <summary>
/// Runs the tab sleep sweep (which also archives stale Today tabs) on a UI timer, only while the
/// window is visible, as the Mac does (State/TabSleepManager.swift:84-86).
/// </summary>
public sealed class SleepScheduler
{
    private readonly TabSleepManager _manager;
    private readonly DispatcherQueueTimer _timer;
    private bool _running;

    public SleepScheduler(TabSleepManager manager, DispatcherQueue queue)
    {
        _manager = manager;
        _timer = queue.CreateTimer();
        _timer.IsRepeating = true;
        _timer.Tick += async (_, _) =>
        {
            if (_running) return;
            _running = true;
            try { await _manager.SweepAsync().ConfigureAwait(true); }
            finally
            {
                _running = false;
                _timer.Interval = _manager.SweepInterval; // the setting may have changed
            }
        };
    }

    public void SetVisible(bool visible)
    {
        if (visible)
        {
            _timer.Interval = _manager.SweepInterval;
            if (!_timer.IsRunning) _timer.Start();
        }
        else
        {
            _timer.Stop();
        }
    }
}
