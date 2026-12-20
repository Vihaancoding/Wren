using System.Reflection;
using System.Text.Json;
using ArcXWin.Models;
using ArcXWin.Services;
using ArcXWin.Views;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.Web.WebView2.Core;

namespace ArcXWin;

public sealed partial class MainWindow : Window
{
    private readonly List<Profile> _profiles;
    private readonly List<Space> _spaces;
    private readonly List<ArchivedTab> _archive;
    private readonly Dictionary<Guid, Task<CoreWebView2Environment>> _envs = new();
    private readonly Dictionary<Guid, Dictionary<string, HistoryEntry>> _histories = new();
    private readonly HashSet<Guid> _historyDirtyProfiles = new();
    private readonly DispatcherQueueTimer _tick;
    private readonly DispatcherQueueTimer _saveTimer;
    private readonly StartPage _start = new();
    private readonly CommandPalette _bar = new();
    private List<Suggestion> _bookmarkFlat = new();
    private Space _space = null!;
    private TabItem? _current;
    private string? _pageScript;
    private bool _syncing;
    private bool _dirty;
    private bool _sidebarHidden;

    public MainWindow()
    {
        InitializeComponent();
        AppWindow.Resize(new Windows.Graphics.SizeInt32(1360, 860));
        // Like the Mac window: translucent material under the sidebar, the page on a rounded panel.
        SystemBackdrop = new Microsoft.UI.Xaml.Media.MicaBackdrop();
        _peekTimer = Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread().CreateTimer();
        _peekTimer.Interval = TimeSpan.FromMilliseconds(450);
        _peekTimer.IsRepeating = false;
        _peekTimer.Tick += (_, _) => { _peeking = false; ApplySidebarLayout(); };
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(TitleStrip);
        AppWindow.TitleBar.ButtonBackgroundColor = Microsoft.UI.Colors.Transparent;
        AppWindow.TitleBar.ButtonInactiveBackgroundColor = Microsoft.UI.Colors.Transparent;

        var (profiles, spaces, current) = WorkspaceStore.Load();
        _profiles = profiles;
        _spaces = spaces;
        _archive = WorkspaceStore.LoadArchive();
        LoadLibrary();

        PinnedList.ItemsSource = _pinnedView;
        PinnedList.ItemTemplateSelector = new Views.PinnedTemplateSelector
        {
            Tab = (DataTemplate)Root.Resources["TabRow"],
            Folder = (DataTemplate)Root.Resources["FolderRowTemplate"]
        };

        _start.OpenQuery = q => OpenInNewTab(UrlParser.Destination(q));
        _start.OpenUrl = OpenInNewTab;
        _start.SelectSpace = s => _ = ActivateSpaceAsync(s);
        _start.SelectTab = t => _ = SelectTabAsync(t);
        _bar.Provider = BuildItems;
        Grid.SetColumnSpan(_bar, 2);
        Root.Children.Add(_bar);

        var queue = DispatcherQueue.GetForCurrentThread();
        _tick = queue.CreateTimer();
        _tick.Interval = TimeSpan.FromMinutes(1);
        _tick.Tick += (_, _) => { SleepIdleTabs(); ArchiveStale(); FlushHistory(); };
        _tick.Start();
        _saveTimer = queue.CreateTimer();
        _saveTimer.Interval = TimeSpan.FromSeconds(4);
        _saveTimer.Tick += (_, _) => { if (_dirty) SaveWorkspace(); };
        _saveTimer.Start();

        Closed += (_, _) => { SaveWorkspace(); FlushHistory(); };
        _ = ActivateSpaceAsync(_spaces.FirstOrDefault(s => s.Id == current) ?? _spaces[0]);
    }

    // ---- library (history and bookmarks kept in memory for the command bar) --------------------------

    /// History belongs to a profile (like the Mac app): spaces that share a profile share its history.
    private Dictionary<string, HistoryEntry> HistoryFor(Guid profileId)
    {
        if (_histories.TryGetValue(profileId, out var h)) return h;
        h = new Dictionary<string, HistoryEntry>();
        foreach (var e in LibraryStore.LoadHistory(profileId, adoptLegacy: profileId == _profiles[0].Id)) h[e.Url] = e;
        return _histories[profileId] = h;
    }

    private Dictionary<string, HistoryEntry> _history => HistoryFor(_space.ProfileId);

    private void LoadLibrary()
    {
        _histories.Clear();
        _historyDirtyProfiles.Clear();
        RebuildBookmarkIndex();
    }

    private void RebuildBookmarkIndex()
    {
        var flat = new List<Suggestion>();
        void Walk(BookmarkNode n)
        {
            if (n.Url is not null) flat.Add(new Suggestion(n.Url, n.Name));
            if (n.Children is not null) foreach (var c in n.Children) Walk(c);
        }
        foreach (var n in LibraryStore.LoadBookmarks()) Walk(n);
        _bookmarkFlat = flat;
        UpdateStar();
    }

    private void RecordVisit(Guid profileId, string url, string title)
    {
        if (!url.StartsWith("http", StringComparison.OrdinalIgnoreCase)) return;
        var map = HistoryFor(profileId);
        map.TryGetValue(url, out var old);
        map[url] = new HistoryEntry(url, string.IsNullOrWhiteSpace(title) ? (old?.Title ?? "") : title, (old?.Visits ?? 0) + 1, DateTime.UtcNow);
        _historyDirtyProfiles.Add(profileId);
    }

    private void FlushHistory()
    {
        foreach (var id in _historyDirtyProfiles.ToList())
        {
            try
            {
                LibraryStore.SaveHistory(id, HistoryFor(id).Values.OrderByDescending(h => h.LastVisit).Take(50000).ToList());
                _historyDirtyProfiles.Remove(id);
            }
            catch (IOException) { /* retry on the next tick */ }
        }
    }

    private void MarkDirty() => _dirty = true;

    private void SaveWorkspace()
    {
        _dirty = false;
        WorkspaceStore.Save(_profiles, _spaces, _space);
    }

    // ---- profiles: one WebView2 environment (browser process group + data folder) each -------------------

    private Task<CoreWebView2Environment> EnvFor(Guid profileId)
    {
        if (_envs.TryGetValue(profileId, out var existing)) return existing;
        var profile = _profiles.FirstOrDefault(p => p.Id == profileId) ?? _profiles[0];
        var task = CoreWebView2Environment.CreateWithOptionsAsync(null, WorkspaceStore.ProfileDataPath(profile), new CoreWebView2EnvironmentOptions()).AsTask();
        return _envs[profileId] = task;
    }

    private string PageScript()
    {
        if (_pageScript is not null) return _pageScript;
        using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("page.js")!;
        using var r = new StreamReader(s);
        return _pageScript = r.ReadToEnd();
    }

    // ---- tab lifecycle -------------------------------------------------------------------------------

    private async Task<WebView2?> EnsureViewAsync(TabItem tab)
    {
        if (tab.View is { } existing) return existing;

        var view = new WebView2 { HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch };
        tab.View = view;
        try
        {
            await view.EnsureCoreWebView2Async(await EnvFor(tab.ProfileId));
        }
        catch (Exception ex)
        {
            tab.View = null;
            await ShowMessageAsync("Can't start the web engine",
                "ArcX needs the Microsoft Edge WebView2 Runtime (included with Windows 11 and current Windows 10). " + ex.Message);
            return null;
        }
        var core = view.CoreWebView2;
        await core.AddScriptToExecuteOnDocumentCreatedAsync(PageScript());

        foreach (var pattern in ContentBlocker.FilterPatterns())
            core.AddWebResourceRequestedFilter(pattern, CoreWebView2WebResourceContext.All);
        core.WebResourceRequested += (_, e) =>
        {
            try
            {
                var host = new Uri(e.Request.Uri).Host;
                var page = Uri.TryCreate(core.Source, UriKind.Absolute, out var pu) ? pu.Host : "";
                if (ContentBlocker.ShouldBlock(host, page))
                    e.Response = core.Environment.CreateWebResourceResponse(new Windows.Storage.Streams.InMemoryRandomAccessStream(), 403, "Blocked", "");
            }
            catch (Exception) { /* never break a page over blocking */ }
        };

        core.DocumentTitleChanged += (_, _) =>
        {
            tab.Title = string.IsNullOrWhiteSpace(core.DocumentTitle) ? core.Source : core.DocumentTitle;
            if (tab == _current) Title = tab.DisplayTitle + " - ArcX";
            MarkDirty();
        };
        core.SourceChanged += (_, _) =>
        {
            tab.Url = core.Source;
            if (tab.IsPinned && tab.PinnedUrl is null) tab.PinnedUrl = core.Source;
            if (tab == _current) { UpdatePill(); UpdateStar(); }
            MarkDirty();
        };
        core.HistoryChanged += (_, _) => { if (tab == _current) UpdateNav(); };
        core.NavigationStarting += (sender, e) =>
        {
            // Like the Mac app: a link from a pinned tab or favorite to another site opens in Peek.
            if (e.IsUserInitiated && !e.IsRedirected && tab != _peekTab
                && (tab.IsPinned || OwnerOf(tab)?.Favorites.Contains(tab) == true)
                && Uri.TryCreate(e.Uri, UriKind.Absolute, out var to) && to.Scheme.StartsWith("http")
                && Uri.TryCreate(core.Source, UriKind.Absolute, out var from) && from.Host.Length > 0
                && UrlParser.SiteKey(to.Host) != UrlParser.SiteKey(from.Host))
            {
                e.Cancel = true;
                _ = OpenPeekAsync(e.Uri, tab.ProfileId);
                return;
            }
            if (tab == _current) LoadBar.Visibility = Visibility.Visible;
        };
        core.NavigationCompleted += (_, e) =>
        {
            if (tab == _current) LoadBar.Visibility = Visibility.Collapsed;
            if (e.IsSuccess) RecordVisit(tab.ProfileId, core.Source, core.DocumentTitle);
        };
        core.FaviconChanged += (_, _) => { tab.FaviconUrl = string.IsNullOrEmpty(core.FaviconUri) ? null : core.FaviconUri; MarkDirty(); };
        core.NewWindowRequested += (_, e) =>
        {
            // Sized popups (OAuth sign-in windows) must keep window.opener, so let WebView2 open them itself.
            if (e.WindowFeatures.HasSize) return;
            e.Handled = true;
            OpenInNewTab(e.Uri);
        };
        core.ContainsFullScreenElementChanged += (_, _) => SetFullScreen(core.ContainsFullScreenElement);
        core.WebMessageReceived += (_, e) => HandleMessage(tab, core, e.WebMessageAsJson);

        if (!string.IsNullOrEmpty(tab.Url)) core.Navigate(tab.Url);
        return view;
    }

    private Space? OwnerOf(TabItem tab) => _spaces.FirstOrDefault(s => s.AllTabs.Contains(tab));

    private TabItem AddTab(string url, Space? into = null)
    {
        var space = into ?? _space;
        var t = new TabItem { Url = url, Title = "New Tab", ProfileId = space.ProfileId };
        space.Tabs.Add(t);
        MarkDirty();
        return t;
    }

    private void OpenInNewTab(string url) => _ = SelectTabAsync(AddTab(url));

    private void List_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_syncing) return;
        var selected = ((ListViewBase)sender).SelectedItem;
        if (selected is FolderRow fr)
        {
            if (!_space.CollapsedFolders.Remove(fr.Name)) _space.CollapsedFolders.Add(fr.Name);
            MarkDirty();
            RebuildPinnedView();
            return;
        }
        if (selected is not TabItem tab || tab == _current) return;
        _ = SelectTabAsync(tab);
    }

    private void Fav_ItemClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is TabItem t && t != _current) _ = SelectTabAsync(t);
    }

    private void SyncSelection()
    {
        _syncing = true;
        FavGrid.SelectedItem = _current is not null && _space.Favorites.Contains(_current) ? _current : null;
        PinnedList.SelectedItem = _current is not null && _space.Pinned.Contains(_current) ? _current : null;
        TabList.SelectedItem = _current is not null && _space.Tabs.Contains(_current) ? _current : null;
        _syncing = false;
    }

    private async Task SelectTabAsync(TabItem? tab)
    {
        var previous = _current;
        _current = tab;
        if (tab is not null && tab == _split) _split = null;
        _space.SelectedTabId = tab?.Id;
        PasswordBar.IsOpen = false;
        LoadBar.Visibility = Visibility.Collapsed;
        SyncSelection();
        UpdatePill();
        UpdateNav();
        UpdateStar();
        Title = tab is null ? "ArcX" : tab.DisplayTitle + " - ArcX";

        if (tab is null)
        {
            ShowStart();
            if (previous?.View is { CoreWebView2: not null } p) _ = BackgroundAsync(previous, p);
            MarkDirty();
            return;
        }

        tab.LastActive = DateTime.UtcNow;
        var view = await EnsureViewAsync(tab);
        if (view is null || _current != tab) return;     // failed, or the user clicked another tab meanwhile

        view.CoreWebView2.MemoryUsageTargetLevel = CoreWebView2MemoryUsageTargetLevel.Normal;
        if (view.CoreWebView2.IsSuspended) view.CoreWebView2.Resume();
        await HostAsync();
        if (_current != tab) return;
        UpdateNav();
        if (previous is not null && previous != tab && previous.View is { CoreWebView2: not null } pv) _ = BackgroundAsync(previous, pv);
        MarkDirty();
    }

    private void ShowStart()
    {
        _start.Refresh(_space, _spaces, _history.Values);
        WebHost.Children.Clear();
        WebHost.Children.Add(_start);
        _start.FocusSearch();
    }

    // Background tabs: drop to low memory use and suspend scripts/rendering (no CPU while hidden).
    private static async Task BackgroundAsync(TabItem tab, WebView2 view)
    {
        tab.LastActive = DateTime.UtcNow;
        try
        {
            var core = view.CoreWebView2;
            core.MemoryUsageTargetLevel = CoreWebView2MemoryUsageTargetLevel.Low;
            await core.TrySuspendAsync();
        }
        catch (Exception) { /* page refused to suspend; the Low target still applies */ }
    }

    // After the sleep time, close a background tab's WebView2 entirely. The tab keeps its URL and title.
    private void SleepIdleTabs()
    {
        var minutes = AppSettings.Current.SleepMinutes;
        if (minutes <= 0) return;
        var now = DateTime.UtcNow;
        foreach (var t in _spaces.SelectMany(s => s.AllTabs).Where(t => t != _current && t.View is not null && now - t.LastActive > TimeSpan.FromMinutes(minutes)).ToList())
        {
            try { if (t.View!.CoreWebView2?.IsDocumentPlayingAudio == true) continue; } catch (Exception) { }
            t.View!.Close();
            t.View = null;
        }
    }

    /// Archives tabs below the divider that haven't been used for the configured time (default 12 h).
    private void ArchiveStale()
    {
        var hours = AppSettings.Current.ArchiveHours;
        if (hours <= 0) return;
        var cutoff = DateTime.UtcNow - TimeSpan.FromHours(hours);
        foreach (var s in _spaces)
            foreach (var t in s.Tabs.Where(t => t != _current && t.LastActive < cutoff).ToList())
                ArchiveAndRemove(s, t, "unused");
    }

    private void ArchiveAndRemove(Space space, TabItem tab, string reason)
    {
        if (!string.IsNullOrEmpty(tab.Url) && tab.Url.StartsWith("http", StringComparison.OrdinalIgnoreCase))
        {
            _archive.Insert(0, new ArchivedTab(space.Id, tab.Url, tab.DisplayTitle, reason, DateTime.UtcNow));
            WorkspaceStore.SaveArchive(_archive);
        }
        if (tab == _current) WebHost.Children.Clear();
        if (tab == _split) { _split = null; _ = HostAsync(); }
        tab.View?.Close();
        tab.View = null;
        space.Tabs.Remove(tab);
        MarkDirty();
    }

    private async void CloseTab(TabItem tab)
    {
        var space = OwnerOf(tab);
        if (space is null) return;
        var wasCurrent = tab == _current;
        TabItem? next = null;
        if (wasCurrent)
        {
            var i = space.Tabs.IndexOf(tab);
            next = space.Tabs.Where(t => t != tab).ElementAtOrDefault(Math.Max(0, i < 0 ? 0 : Math.Min(i, space.Tabs.Count - 2)));
        }

        if (space.Pinned.Contains(tab) || space.Favorites.Contains(tab))
        {
            // Pinned tabs and favorites unload and go back to their pinned page instead of disappearing.
            if (wasCurrent) WebHost.Children.Clear();
            tab.View?.Close();
            tab.View = null;
            if (tab.PinnedUrl is not null) tab.Url = tab.PinnedUrl;
        }
        else
        {
            ArchiveAndRemove(space, tab, "closed");
        }
        if (wasCurrent) await SelectTabAsync(next);
    }

    private void SetFullScreen(bool on)
    {
        AppWindow.SetPresenter(on ? AppWindowPresenterKind.FullScreen : AppWindowPresenterKind.Default);
        ApplySidebarLayout();
        if (on) { SidebarCol.Width = new GridLength(0); Sidebar.Visibility = Visibility.Collapsed; EdgeHover.Visibility = Visibility.Collapsed; }
    }

    private bool _peeking;
    private readonly Microsoft.UI.Dispatching.DispatcherQueueTimer _peekTimer;

    private void SetSidebarHidden(bool hidden)
    {
        _sidebarHidden = hidden;
        _peeking = false;
        ApplySidebarLayout();
    }

    /// Docked: 264 column. Hidden: no column, a hover strip on the left edge, and the sidebar floats over the page while peeking.
    private void ApplySidebarLayout()
    {
        var docked = !_sidebarHidden;
        SidebarCol.Width = new GridLength(docked ? 264 : 0);
        Sidebar.SetValue(Grid.ColumnSpanProperty, docked ? 1 : 2);
        Sidebar.HorizontalAlignment = docked ? HorizontalAlignment.Stretch : HorizontalAlignment.Left;
        Sidebar.Width = docked ? double.NaN : 264;
        Sidebar.Margin = docked ? new Thickness(0) : new Thickness(8, 8, 0, 8);
        Sidebar.CornerRadius = new CornerRadius(docked ? 0 : 12);
        Sidebar.BorderThickness = new Thickness(docked ? 0 : 1);
        Sidebar.BorderBrush = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["ArcFloatingEdge"];
        Sidebar.Background = docked ? null : (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["ArcFloating"];
        Sidebar.Visibility = docked || _peeking ? Visibility.Visible : Visibility.Collapsed;
        EdgeHover.Visibility = docked ? Visibility.Collapsed : Visibility.Visible;
        ShowSidebarBtn.Visibility = Visibility.Collapsed;
        // Leave room for the caption buttons' drag strip only; nothing else sits in it now.
    }

    private void Edge_PointerEntered(object sender, Microsoft.UI.Xaml.Input.PointerRoutedEventArgs e)
    {
        if (!_sidebarHidden) return;
        _peekTimer.Stop();
        _peeking = true;
        ApplySidebarLayout();
    }

    private void Sidebar_PointerEntered(object sender, Microsoft.UI.Xaml.Input.PointerRoutedEventArgs e) => _peekTimer.Stop();

    private void Sidebar_PointerExited(object sender, Microsoft.UI.Xaml.Input.PointerRoutedEventArgs e)
    {
        if (_sidebarHidden && _peeking) _peekTimer.Start();
    }

    private void HideSidebar_Click(object s, RoutedEventArgs e) => SetSidebarHidden(!_sidebarHidden);
    private void ShowSidebar_Click(object s, RoutedEventArgs e) => SetSidebarHidden(false);

    // ---- page messages: shortcuts, save password, autofill -----------------------------------------------

    private void HandleMessage(TabItem tab, CoreWebView2 core, string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            switch (root.GetProperty("t").GetString())
            {
                case "peek" when tab == _current || tab == _split:
                    if (root.GetProperty("url").GetString() is { } purl && purl.StartsWith("http", StringComparison.OrdinalIgnoreCase)) _ = OpenPeekAsync(purl, tab.ProfileId);
                    break;
                case "esc" when tab == _peekTab:
                    ClosePeek();
                    break;
                case "key" when tab == _peekTab:
                    if (root.GetProperty("key").GetString() == "w") ClosePeek();
                    break;
                case "key" when tab == _current || tab == _split:
                    HandleShortcut(root.GetProperty("key").GetString() ?? "", root.GetProperty("shift").GetBoolean(), root.TryGetProperty("alt", out var alt) && alt.GetBoolean());
                    break;
                case "need" when AppSettings.Current.PasswordsEnabled:
                    Autofill(core);
                    break;
                case "save" when tab == _current && AppSettings.Current.PasswordsEnabled:
                    OfferSave(core.Source, root.GetProperty("user").GetString() ?? "", root.GetProperty("pass").GetString() ?? "");
                    break;
            }
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException) { /* malformed page message */ }
    }

    private void HandleShortcut(string key, bool shift, bool alt)
    {
        if (alt)
        {
            if (int.TryParse(key, out var sp) && sp >= 1 && sp <= _spaces.Count) _ = ActivateSpaceAsync(_spaces[sp - 1]);
            return;
        }
        switch (key)
        {
            case "t" when shift: ReopenClosed(); break;
            case "t": ShowCommandBar(newTab: true); break;
            case "k": ShowCommandBar(newTab: false); break;
            case "l": ShowCommandBar(newTab: false, initial: _current?.Url ?? ""); break;
            case "w": if (_current is { } t) CloseTab(t); break;
            case "d": ToggleBookmark(); break;
            case "+": _ = ToggleSplitAsync(); break;
            case "\\": SetSidebarHidden(!_sidebarHidden); break;
            case "tab": CycleTab(shift ? -1 : 1); break;
            default:
                if (int.TryParse(key, out var n) && n >= 1)
                {
                    var all = _space.Pinned.Concat(_space.Tabs).ToList();
                    if (all.Count > 0) _ = SelectTabAsync(n == 9 ? all[^1] : all[Math.Min(n - 1, all.Count - 1)]);
                }
                break;
        }
    }

    private void CycleTab(int step)
    {
        var all = _space.Pinned.Concat(_space.Tabs).ToList();
        if (all.Count == 0) return;
        var i = _current is null ? -1 : all.IndexOf(_current);
        _ = SelectTabAsync(all[((i + step) % all.Count + all.Count) % all.Count]);
    }

    private void ReopenClosed()
    {
        var a = _archive.FirstOrDefault(x => x.Reason == "closed");
        if (a is null) return;
        _archive.Remove(a);
        WorkspaceStore.SaveArchive(_archive);
        var space = _spaces.FirstOrDefault(s => s.Id == a.SpaceId) ?? _space;
        var t = AddTab(a.Url, space);
        if (space == _space) _ = SelectTabAsync(t);
    }

    private static bool SameHost(string a, string b) =>
        Uri.TryCreate(a, UriKind.Absolute, out var ua) && Uri.TryCreate(b, UriKind.Absolute, out var ub)
        && string.Equals(ua.Host, ub.Host, StringComparison.OrdinalIgnoreCase);

    private static void Autofill(CoreWebView2 core)
    {
        // Only fill on https pages, and only with logins saved for this exact host.
        if (!Uri.TryCreate(core.Source, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps) return;
        var match = PasswordStore.Load().FirstOrDefault(l => SameHost(l.Origin, core.Source));
        if (match is null) return;
        core.PostWebMessageAsJson(JsonSerializer.Serialize(new { t = "fill", user = match.Username, pass = match.Password }));
    }

    private void OfferSave(string pageUrl, string user, string pass)
    {
        if (string.IsNullOrEmpty(pass) || !Uri.TryCreate(pageUrl, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps) return;
        var origin = uri.GetLeftPart(UriPartial.Authority);
        var same = PasswordStore.Load().Where(l => SameHost(l.Origin, origin) && l.Username == user).ToList();
        if (same.Any(l => l.Password == pass)) return;       // already saved
        var update = same.Count > 0;

        var action = new Button { Content = update ? "Update" : "Save" };
        action.Click += (_, _) =>
        {
            foreach (var old in same) PasswordStore.Remove(old);
            PasswordStore.Add(new[] { new SavedLogin(origin, user, pass) });
            PasswordBar.IsOpen = false;
        };
        PasswordBar.Title = update ? "Update saved password?" : "Save password?";
        PasswordBar.Message = (user.Length > 0 ? user + " on " : "") + uri.Host;
        PasswordBar.ActionButton = action;
        PasswordBar.IsOpen = true;
    }

    // ---- navigation ----------------------------------------------------------------------------------

    private void UpdateNav()
    {
        var core = _current?.View?.CoreWebView2;
        BackBtn.IsEnabled = core?.CanGoBack ?? false;
        FwdBtn.IsEnabled = core?.CanGoForward ?? false;
    }

    private void UpdatePill()
    {
        if (_current is null || string.IsNullOrEmpty(_current.Url)) { PillText.Text = "Search or enter address"; return; }
        PillText.Text = Uri.TryCreate(_current.Url, UriKind.Absolute, out var u) && u.Host.Length > 0
            ? (u.Host.StartsWith("www.") ? u.Host[4..] : u.Host) + (u.AbsolutePath.Length > 1 ? u.AbsolutePath : "")
            : _current.Url;
    }

    private async void NavigateCurrent(string url)
    {
        if (_current is null) { OpenInNewTab(url); return; }
        var tab = _current;
        tab.Url = url;
        var view = await EnsureViewAsync(tab);
        if (view is null) return;
        if (_current == tab && !WebHost.Children.Contains(view)) await HostAsync();
        view.CoreWebView2.Navigate(url);
    }

    private void Back_Click(object s, RoutedEventArgs e) => _current?.View?.CoreWebView2?.GoBack();
    private void Forward_Click(object s, RoutedEventArgs e) => _current?.View?.CoreWebView2?.GoForward();
    private void Reload_Click(object s, RoutedEventArgs e) => _current?.View?.CoreWebView2?.Reload();
    private void Pill_Click(object s, RoutedEventArgs e) => ShowCommandBar(newTab: false, initial: _current?.Url ?? "");
    private void NewTab_Click(object s, RoutedEventArgs e) => ShowCommandBar(newTab: true);

    private void ShowCommandBar(bool newTab, string initial = "")
    {
        _newTabMode = newTab;
        _bar.Show(newTab ? $"Search {UrlParser.EngineName}, enter website" : "Go to website, search or run a command", initial);
    }

    // ---- keyboard shortcuts (when the sidebar has focus; pages use page.js) --------------------------------

    private void NewTabAccel(KeyboardAccelerator a, KeyboardAcceleratorInvokedEventArgs e) { HandleShortcut("t", false, false); e.Handled = true; }
    private void CommandAccel(KeyboardAccelerator a, KeyboardAcceleratorInvokedEventArgs e) { HandleShortcut("k", false, false); e.Handled = true; }
    private void CloseTabAccel(KeyboardAccelerator a, KeyboardAcceleratorInvokedEventArgs e) { HandleShortcut("w", false, false); e.Handled = true; }
    private void FocusAddressAccel(KeyboardAccelerator a, KeyboardAcceleratorInvokedEventArgs e) { HandleShortcut("l", false, false); e.Handled = true; }
    private void StarAccel(KeyboardAccelerator a, KeyboardAcceleratorInvokedEventArgs e) { ToggleBookmark(); e.Handled = true; }
    private void ReopenAccel(KeyboardAccelerator a, KeyboardAcceleratorInvokedEventArgs e) { ReopenClosed(); e.Handled = true; }
}
