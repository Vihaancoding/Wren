using System.Globalization;
using System.Reflection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Web.WebView2.Core;
using Windows.Storage.Streams;
using Wren.Core.State;

namespace Wren.App.Engine;

/// <summary>
/// The WebView2 side of <see cref="IWebEngine"/>. Owns every web view (one per awake tab), keeps
/// them in one host grid and shows only the visible ones. Reports page facts back through the
/// tab's properties and raises events the shell forwards to the store.
/// </summary>
public sealed class WebView2Engine : IWebEngine
{
    private static readonly MethodInfo? EnsureWithOptions = typeof(WebView2).GetMethod(
        nameof(WebView2.EnsureCoreWebView2Async), [typeof(CoreWebView2Environment), typeof(CoreWebView2ControllerOptions)]);

    private readonly Grid _host;
    private readonly string _dataFolder;
    private readonly Dictionary<TabState, View> _views = [];
    private readonly Dictionary<string, Task<CoreWebView2Environment>> _environments = [];
    private string? _privateFolder;

    public WebView2Engine(Grid host, string dataFolder)
    {
        _host = host;
        _dataFolder = dataFolder;
    }

    /// <summary>True when one environment serves every profile (named profiles); false when each profile has its own folder.</summary>
    public static bool UsesNamedProfiles => EnsureWithOptions is not null;

    /// <summary>A page finished loading: the shell records history.</summary>
    public event Action<TabState, string, string>? PageLoaded;

    /// <summary>The page asked for a new window (target=_blank, window.open).</summary>
    public event Action<TabState, string>? NewWindowRequested;

    /// <summary>The page set or cleared fullscreen.</summary>
    public event Action<TabState, bool>? FullScreenChanged;

    public IReadOnlyDictionary<TabState, byte[]> Snapshots => _snapshots;
    private readonly Dictionary<TabState, byte[]> _snapshots = [];

    public string? EngineVersion { get; private set; }

    /// <summary>Starts the browser process early so the first tab opens fast.</summary>
    public async Task WarmUpAsync()
    {
        var env = await EnvironmentFor(UsesNamedProfiles ? "shared" : "default").ConfigureAwait(true);
        EngineVersion = env.BrowserVersionString;
    }

    // ── IWebEngine ────────────────────────────────────────────────────────────

    public void Attach(TabState tab, ProfileState profile, bool isPrivate, WakeRequest request)
    {
        if (_views.ContainsKey(tab)) return;
        var control = new WebView2 { Visibility = Visibility.Collapsed };
        var view = new View(tab, control, isPrivate);
        _views[tab] = view;
        _host.Children.Add(control);
        _ = InitializeAsync(view, profile, request);
    }

    public void Detach(TabState tab)
    {
        if (!_views.Remove(tab, out var view)) return;
        view.Detached = true;
        _host.Children.Remove(view.Control);
        view.Control.Close();
    }

    public void Navigate(TabState tab, string url)
    {
        if (!_views.TryGetValue(tab, out var view)) return;
        if (view.Core is { } core) core.Navigate(url);
        else view.PendingUrl = url;
    }

    public void CaptureSnapshot(TabState tab) => _ = CaptureSnapshotAsync(tab);

    public void ClearSnapshot(TabState tab) => _snapshots.Remove(tab);

    public async Task<bool> CanSleepAsync(TabState tab)
    {
        if (!_views.TryGetValue(tab, out var view) || view.Core is not { } core) return true;
        if (core.IsDocumentPlayingAudio || core.ContainsFullScreenElement) return false;
        try
        {
            var busy = await core.ExecuteScriptAsync(
                "!!(document.pictureInPictureElement) || Array.from(document.querySelectorAll('video,audio')).some(m => !m.paused)")
                .AsTask().ConfigureAwait(true);
            return busy != "true";
        }
        catch (InvalidOperationException) { return true; }
    }

    public async Task<SleepCapture> CaptureForSleepAsync(TabState tab)
    {
        if (!_views.TryGetValue(tab, out var view) || view.Core is not { } core) return new SleepCapture(null, null);
        await CaptureSnapshotAsync(tab).ConfigureAwait(true);
        try
        {
            var result = await core.ExecuteScriptAsync("window.scrollY").AsTask().ConfigureAwait(true);
            // WebView2 has no session-state API: a woken tab reloads its URL and restores scroll by script.
            return double.TryParse(result, NumberStyles.Float, CultureInfo.InvariantCulture, out var y)
                ? new SleepCapture(y, null) : new SleepCapture(null, null);
        }
        catch (InvalidOperationException) { return new SleepCapture(null, null); }
    }

    public (string? Url, byte[]? State) LiveState(TabState tab)
    {
        if (_views.TryGetValue(tab, out var view) && view.Core is { } core && IsReal(core.Source)) return (core.Source, null);
        return (tab.Url, null);
    }

    public void ReleasePrivateData()
    {
        // InPrivate data lives only while an InPrivate view exists; the last one has closed.
        // In folder-per-profile mode the private folder is removed when the browser lets go of it.
        if (_privateFolder is { } folder)
        {
            _environments.Remove(folder);
            _privateFolder = null;
            _ = DeleteFolderLaterAsync(folder);
        }
    }

    public async Task DeleteProfileDataAsync(ProfileState profile)
    {
        if (UsesNamedProfiles)
        {
            // The profile has no views left; its data sits in the shared user data folder.
            await DeleteFolderLaterAsync(Path.Combine(_dataFolder, "WebView", "EBWebView", profile.EngineProfileName)).ConfigureAwait(true);
        }
        else
        {
            var folder = Path.Combine(_dataFolder, "Profiles", profile.EngineProfileName);
            _environments.Remove(folder);
            await DeleteFolderLaterAsync(folder).ConfigureAwait(true);
        }
    }

    // ── Shell commands ────────────────────────────────────────────────────────

    public void GoBack(TabState tab) { if (CoreOf(tab) is { CanGoBack: true } c) c.GoBack(); }
    public void GoForward(TabState tab) { if (CoreOf(tab) is { CanGoForward: true } c) c.GoForward(); }
    public void Reload(TabState tab) => CoreOf(tab)?.Reload();
    public void Stop(TabState tab) => CoreOf(tab)?.Stop();

    /// <summary>Shows the selected tab, and its split partner side by side; hides every other view.</summary>
    public void Show(TabState? primary, TabState? split)
    {
        foreach (var (tab, view) in _views)
        {
            var visible = ReferenceEquals(tab, primary) || ReferenceEquals(tab, split);
            view.Control.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
            Grid.SetColumn(view.Control, ReferenceEquals(tab, split) ? 1 : 0);
            if (ReferenceEquals(tab, primary) && view.Core is not null) view.Control.Focus(FocusState.Programmatic);
        }
        _host.ColumnDefinitions[1].Width = split is null ? new GridLength(0) : new GridLength(1, GridUnitType.Star);
    }

    // ── Internals ─────────────────────────────────────────────────────────────

    private sealed class View(TabState tab, WebView2 control, bool isPrivate)
    {
        public TabState Tab { get; } = tab;
        public WebView2 Control { get; } = control;
        public bool IsPrivate { get; } = isPrivate;
        public CoreWebView2? Core { get; set; }
        public string? PendingUrl { get; set; }
        public double? PendingScroll { get; set; }
        public bool Detached { get; set; }
    }

    private CoreWebView2? CoreOf(TabState tab) => _views.TryGetValue(tab, out var v) ? v.Core : null;

    private static bool IsReal(string? url) => !string.IsNullOrEmpty(url) && url != "about:blank";

    private Task<CoreWebView2Environment> EnvironmentFor(string folderKey)
    {
        if (_environments.TryGetValue(folderKey, out var existing)) return existing;
        var folder = folderKey switch
        {
            "shared" => Path.Combine(_dataFolder, "WebView"),
            "default" => Path.Combine(_dataFolder, "WebView"),
            _ => folderKey,
        };
        Directory.CreateDirectory(folder);
        var options = new CoreWebView2EnvironmentOptions { AreBrowserExtensionsEnabled = true };
        var task = CoreWebView2Environment.CreateWithOptionsAsync(null, folder, options).AsTask();
        _environments[folderKey] = task;
        return task;
    }

    private async Task InitializeAsync(View view, ProfileState profile, WakeRequest request)
    {
        try
        {
            if (UsesNamedProfiles)
            {
                var env = await EnvironmentFor("shared").ConfigureAwait(true);
                var options = env.CreateCoreWebView2ControllerOptions();
                options.ProfileName = profile.EngineProfileName;
                options.IsInPrivateModeEnabled = view.IsPrivate;
                await ((Windows.Foundation.IAsyncAction)EnsureWithOptions!.Invoke(view.Control, [env, options])!).AsTask().ConfigureAwait(true);
            }
            else
            {
                string folder;
                if (view.IsPrivate)
                {
                    _privateFolder ??= Path.Combine(Path.GetTempPath(), "Wren-Private-" + Guid.NewGuid().ToString("N"));
                    folder = _privateFolder;
                }
                else
                {
                    folder = Path.Combine(_dataFolder, "Profiles", profile.EngineProfileName);
                }
                var env = await EnvironmentFor(folder).ConfigureAwait(true);
                await view.Control.EnsureCoreWebView2Async(env).AsTask().ConfigureAwait(true);
            }
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or InvalidOperationException or TargetInvocationException)
        {
            view.Tab.IsLoading = false;
            view.Tab.Title = "Couldn't start the web engine";
            return;
        }
        if (view.Detached) return;

        var core = view.Control.CoreWebView2;
        view.Core = core;
        Wire(view, core);

        var url = view.PendingUrl ?? request.LoadUrl;
        view.PendingUrl = null;
        view.PendingScroll = request.ScrollRestore;
        if (url is not null) core.Navigate(url);
    }

    private void Wire(View view, CoreWebView2 core)
    {
        var tab = view.Tab;
        core.SourceChanged += (_, _) => { if (IsReal(core.Source)) tab.Url = core.Source; };
        core.DocumentTitleChanged += (_, _) => { if (!string.IsNullOrEmpty(core.DocumentTitle)) tab.Title = core.DocumentTitle; };
        core.FaviconChanged += (_, _) => tab.FaviconUrl = string.IsNullOrEmpty(core.FaviconUri) ? null : core.FaviconUri;
        core.IsDocumentPlayingAudioChanged += (_, _) => tab.IsPlayingAudio = core.IsDocumentPlayingAudio;
        core.ContainsFullScreenElementChanged += (_, _) => FullScreenChanged?.Invoke(tab, core.ContainsFullScreenElement);
        core.HistoryChanged += (_, _) => { tab.CanGoBack = core.CanGoBack; tab.CanGoForward = core.CanGoForward; };
        core.NavigationStarting += (_, _) => { tab.IsLoading = true; tab.Progress = 0.1; };
        core.ContentLoading += (_, _) => tab.Progress = 0.5;
        core.NavigationCompleted += (sender, e) =>
        {
            tab.IsLoading = false;
            tab.Progress = 1;
            tab.CanGoBack = core.CanGoBack;
            tab.CanGoForward = core.CanGoForward;
            if (view.PendingScroll is double y)
            {
                view.PendingScroll = null;
                _ = core.ExecuteScriptAsync(string.Create(CultureInfo.InvariantCulture, $"window.scrollTo(0,{y})"));
            }
            if (e.IsSuccess && IsReal(core.Source)) PageLoaded?.Invoke(tab, core.Source, core.DocumentTitle ?? "");
        };
        core.NewWindowRequested += (_, e) =>
        {
            e.Handled = true;
            if (IsReal(e.Uri)) NewWindowRequested?.Invoke(tab, e.Uri);
        };
        core.DownloadStarting += (_, e) =>
        {
            tab.ActiveDownloads++;
            e.DownloadOperation.StateChanged += (_, _) =>
            {
                if (e.DownloadOperation.State != CoreWebView2DownloadState.InProgress) tab.ActiveDownloads = Math.Max(0, tab.ActiveDownloads - 1);
            };
        };
        core.ProcessFailed += (_, e) => OnProcessFailed(view, e);
    }

    /// <summary>A crashed renderer reloads its page; a lost browser process restarts every view.</summary>
    private void OnProcessFailed(View view, CoreWebView2ProcessFailedEventArgs e)
    {
        switch (e.ProcessFailedKind)
        {
            case CoreWebView2ProcessFailedKind.RenderProcessExited:
            case CoreWebView2ProcessFailedKind.RenderProcessUnresponsive:
            case CoreWebView2ProcessFailedKind.FrameRenderProcessExited:
                view.Core?.Reload();
                break;
            case CoreWebView2ProcessFailedKind.BrowserProcessExited:
                _environments.Clear();
                foreach (var (tab, old) in _views.ToList())
                {
                    var url = tab.Url;
                    var visibility = old.Control.Visibility;
                    var column = Grid.GetColumn(old.Control);
                    Detach(tab);
                    var replacement = new WebView2 { Visibility = visibility };
                    Grid.SetColumn(replacement, column);
                    var fresh = new View(tab, replacement, old.IsPrivate);
                    _views[tab] = fresh;
                    _host.Children.Add(replacement);
                    _ = InitializeAsync(fresh, ProfileOf(tab), new WakeRequest(null, url, null));
                }
                break;
            default:
                break;
        }
    }

    /// <summary>Set by the shell so a restarted view finds its profile.</summary>
    public Func<TabState, ProfileState>? ProfileResolver { get; set; }

    private ProfileState ProfileOf(TabState tab) =>
        ProfileResolver?.Invoke(tab) ?? throw new InvalidOperationException("No profile resolver set.");

    private async Task CaptureSnapshotAsync(TabState tab)
    {
        if (CoreOf(tab) is not { } core) return;
        try
        {
            using var stream = new InMemoryRandomAccessStream();
            await core.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Jpeg, stream).AsTask().ConfigureAwait(true);
            var bytes = new byte[stream.Size];
            stream.Seek(0);
            using var reader = new DataReader(stream);
            await reader.LoadAsync((uint)stream.Size).AsTask().ConfigureAwait(true);
            reader.ReadBytes(bytes);
            _snapshots[tab] = bytes;
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or InvalidOperationException)
        {
            // A view that is not on screen may refuse; the tab simply has no snapshot.
        }
    }

    private static async Task DeleteFolderLaterAsync(string folder)
    {
        // The browser process releases files a moment after its last view closes.
        for (var attempt = 0; attempt < 5; attempt++)
        {
            await Task.Delay(TimeSpan.FromSeconds(2)).ConfigureAwait(false);
            try
            {
                if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
                return;
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}
