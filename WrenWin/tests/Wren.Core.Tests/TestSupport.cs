using Wren.Core.Persistence;
using Wren.Core.State;
using Wren.Core.Time;

namespace Wren.Core.Tests;

/// <summary>An engine that records calls and lets tests decide whether a tab can sleep.</summary>
internal sealed class FakeEngine : IWebEngine
{
    public List<string> Calls { get; } = [];
    public HashSet<Guid> Busy { get; } = [];
    public Dictionary<Guid, string> LiveUrls { get; } = [];
    public int PrivateReleases { get; private set; }
    public List<Guid> DeletedProfiles { get; } = [];
    public Dictionary<Guid, WakeRequest> LastWake { get; } = [];

    public void Attach(TabState tab, ProfileState profile, bool isPrivate, WakeRequest request)
    {
        Calls.Add($"attach:{tab.Title}:{(isPrivate ? "private" : profile.Name)}");
        LastWake[tab.Id] = request;
    }

    public void Detach(TabState tab) => Calls.Add($"detach:{tab.Title}");
    public void Navigate(TabState tab, string url) => Calls.Add($"navigate:{tab.Title}:{url}");
    public void CaptureSnapshot(TabState tab) => Calls.Add($"snapshot:{tab.Title}");
    public void ClearSnapshot(TabState tab) => Calls.Add($"clearSnapshot:{tab.Title}");
    public Task<bool> CanSleepAsync(TabState tab) => Task.FromResult(!Busy.Contains(tab.Id));
    public Task<SleepCapture> CaptureForSleepAsync(TabState tab) => Task.FromResult(new SleepCapture(120, [1, 2, 3]));
    public (string? Url, byte[]? State) LiveState(TabState tab) => (LiveUrls.GetValueOrDefault(tab.Id), null);
    public void ReleasePrivateData() => PrivateReleases++;

    public Task DeleteProfileDataAsync(ProfileState profile)
    {
        DeletedProfiles.Add(profile.Id);
        return Task.CompletedTask;
    }
}

internal sealed class Harness : IDisposable
{
    public static readonly DateTimeOffset Start = new(2026, 12, 21, 9, 0, 0, TimeSpan.Zero);

    public Harness(bool withFiles = false)
    {
        Clock = new ManualScheduler(Start);
        Engine = new FakeEngine();
        if (withFiles)
        {
            Directory = Path.Combine(Path.GetTempPath(), "wren-tests-" + Guid.NewGuid().ToString("N"));
            Files = new FileStore(Directory);
        }
        Store = new BrowserStore(Engine, Clock, Clock, Settings.InMemory(), Files);
    }

    public ManualScheduler Clock { get; }
    public FakeEngine Engine { get; }
    public BrowserStore Store { get; }
    public FileStore? Files { get; }
    public string? Directory { get; }

    /// <summary>A store restored from nothing: profile "Default", space "Personal".</summary>
    public static Harness Fresh(bool withFiles = false)
    {
        var h = new Harness(withFiles);
        h.Store.Restore();
        return h;
    }

    public SpaceState Space => Store.CurrentSpace!;

    public TabState Open(string title, string url = "", bool select = true, SpaceState? space = null)
    {
        var tab = Store.NewTab(url.Length > 0 ? url : $"https://{title.ToLowerInvariant()}.example/", space, select)!;
        tab.Title = title;
        return tab;
    }

    public void Dispose()
    {
        Files?.Dispose();
        if (Directory is not null && System.IO.Directory.Exists(Directory)) System.IO.Directory.Delete(Directory, recursive: true);
    }
}
