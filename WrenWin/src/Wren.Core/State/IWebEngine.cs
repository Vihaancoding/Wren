namespace Wren.Core.State;

/// <summary>What the engine should do when a sleeping tab wakes (BrowserState.swift:633-653).</summary>
/// <param name="RestoreState">Saved engine session state to restore instead of loading the URL.</param>
/// <param name="LoadUrl">URL to load when there is no saved state; null shows the start page.</param>
/// <param name="ScrollRestore">Scroll position to restore after the load, if any.</param>
public sealed record WakeRequest(byte[]? RestoreState, string? LoadUrl, double? ScrollRestore);

/// <summary>State captured from a live web view just before it is destroyed.</summary>
public sealed record SleepCapture(double? ScrollY, byte[]? InteractionState);

/// <summary>
/// The web engine as seen by the core. The Windows implementation wraps WebView2; tests use a
/// fake. The core decides *when*; the engine only does what it is told and reports facts back
/// through the tab's properties (Url, Title, IsLoading, ...).
/// </summary>
public interface IWebEngine
{
    /// <summary>Creates a web view for the tab in the given profile (or the shared private session).</summary>
    void Attach(TabState tab, ProfileState profile, bool isPrivate, WakeRequest request);

    /// <summary>Destroys the tab's web view and frees its memory.</summary>
    void Detach(TabState tab);

    /// <summary>Navigates an awake tab.</summary>
    void Navigate(TabState tab, string url);

    /// <summary>Takes the small snapshot shown while the tab sleeps or wakes.</summary>
    void CaptureSnapshot(TabState tab);

    /// <summary>Drops the snapshot (e.g. the page it showed is no longer the tab's page).</summary>
    void ClearSnapshot(TabState tab);

    /// <summary>
    /// False while the tab plays media, is in Picture in Picture or fullscreen, uses the camera
    /// or microphone, or downloads (BrowserState.swift:669-680).
    /// </summary>
    Task<bool> CanSleepAsync(TabState tab);

    /// <summary>Reads scroll position and session state before sleeping.</summary>
    Task<SleepCapture> CaptureForSleepAsync(TabState tab);

    /// <summary>The live URL and session state of an awake tab, for saving.</summary>
    (string? Url, byte[]? State) LiveState(TabState tab);

    /// <summary>Forgets all private browsing data (last private tab closed).</summary>
    void ReleasePrivateData();

    /// <summary>Deletes a profile's cookies, storage and cache from disk.</summary>
    Task DeleteProfileDataAsync(ProfileState profile);
}

/// <summary>An engine that does nothing; for headless tools and as a safe default.</summary>
public sealed class NullWebEngine : IWebEngine
{
    public void Attach(TabState tab, ProfileState profile, bool isPrivate, WakeRequest request) { }
    public void Detach(TabState tab) { }
    public void Navigate(TabState tab, string url) { }
    public void CaptureSnapshot(TabState tab) { }
    public void ClearSnapshot(TabState tab) { }
    public Task<bool> CanSleepAsync(TabState tab) => Task.FromResult(true);
    public Task<SleepCapture> CaptureForSleepAsync(TabState tab) => Task.FromResult(new SleepCapture(null, null));
    public (string? Url, byte[]? State) LiveState(TabState tab) => (null, null);
    public void ReleasePrivateData() { }
    public Task DeleteProfileDataAsync(ProfileState profile) => Task.CompletedTask;
}
