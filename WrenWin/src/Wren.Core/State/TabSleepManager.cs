using Wren.Core.Time;

namespace Wren.Core.State;

/// <summary>
/// Puts background tabs to sleep after N minutes without use (State/TabSleepManager.swift).
/// Battery rule: the platform layer runs <see cref="SweepAsync"/> on one low-frequency timer
/// only while a Wren window is visible, and once more as soon as a window becomes visible again.
/// Each sweep also archives stale Today tabs, as on the Mac (TabSleepManager.swift:85-86).
/// </summary>
public sealed class TabSleepManager
{
    private readonly BrowserStore _store;
    private readonly IClock _clock;

    public TabSleepManager(BrowserStore store, IClock clock)
    {
        _store = store;
        _clock = clock;
    }

    public DateTimeOffset? LastSweep { get; private set; }
    public int TabsSleptTotal { get; private set; }

    /// <summary>null = never sleep tabs.</summary>
    public TimeSpan? SleepAfter =>
        _store.Settings.TabSleepMinutes > 0 ? TimeSpan.FromMinutes(_store.Settings.TabSleepMinutes) : null;

    /// <summary>min(60 s, max(15 s, limit / 4)); 10 min gives 60 s. Timer tolerance is half of it.</summary>
    public TimeSpan SweepInterval
    {
        get
        {
            var limit = (SleepAfter ?? TimeSpan.FromMinutes(10)).TotalSeconds;
            return TimeSpan.FromSeconds(Math.Min(60, Math.Max(15, limit / 4)));
        }
    }

    /// <summary>Returns how many tabs went to sleep.</summary>
    public async Task<int> SweepAsync()
    {
        _store.ArchiveStaleTodayTabs();
        if (SleepAfter is not { } limit) return 0;
        var now = _clock.Now;
        LastSweep = now;
        var candidates = _store.AllTabs
            .Where(t => !t.IsPrivate && t.IsAwake && !_store.IsVisible(t) && now - t.LastActive >= limit)
            .ToList();
        var slept = 0;
        foreach (var tab in candidates)
        {
            if (await _store.SleepTabAsync(tab).ConfigureAwait(true)) slept++;
        }
        TabsSleptTotal += slept;
        return slept;
    }

    /// <summary>Sleeps every background tab now, still respecting the media, PiP and download rules.</summary>
    public async Task<int> SleepAllBackgroundTabsAsync()
    {
        var slept = 0;
        foreach (var tab in _store.AllTabs.Where(t => !t.IsPrivate && t.IsAwake && !_store.IsVisible(t)).ToList())
        {
            if (await _store.SleepTabAsync(tab).ConfigureAwait(true)) slept++;
        }
        TabsSleptTotal += slept;
        return slept;
    }
}
