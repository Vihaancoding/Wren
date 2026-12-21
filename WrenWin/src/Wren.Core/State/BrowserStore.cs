using System.Collections.ObjectModel;
using Wren.Core.Models;
using Wren.Core.Persistence;
using Wren.Core.Rules;
using Wren.Core.Time;

namespace Wren.Core.State;

/// <summary>A closed tab that ⇧⌘T / Ctrl+Shift+T can bring back to the same place.</summary>
public sealed record ClosedTab(TabRecord Record, Guid SpaceId, int Index, bool Pinned);

/// <summary>What Tidy did, for the feedback line under the button (BrowserState.swift:1644-1657).</summary>
public sealed record TidyResult(int Archived, bool Regrouped)
{
    public string Message => (Archived, Regrouped) switch
    {
        (0, false) => "Already tidy",
        (0, true) => "Grouped tabs by site",
        (var n, false) => $"Archived {n} duplicate tab{(n == 1 ? "" : "s")}",
        (var n, true) => $"Archived {n} duplicate{(n == 1 ? "" : "s")}, grouped by site",
    };
}

/// <summary>
/// The single source of truth for profiles, spaces, tabs, favorites, history, bookmarks and the
/// archive: the Windows counterpart of the Mac's BrowserState (State/BrowserState.swift).
/// Views read it and call its commands; nothing else changes this state. Not thread-safe: use
/// it from the UI thread only, as the Mac uses @MainActor.
/// </summary>
public sealed class BrowserStore : Observable
{
    public const int ReopenStackLimit = 50;      // BrowserState.swift:889
    public const int ArchiveLimit = 2000;         // BrowserState.swift:1606
    public const int HistoryLimit = 20_000;       // BrowserState.swift:1430
    public static readonly TimeSpan HistoryMergeWindow = TimeSpan.FromSeconds(60); // :1437
    public static readonly TimeSpan SaveDebounce = TimeSpan.FromSeconds(1.0);      // :520
    public static readonly TimeSpan TidyFeedbackDuration = TimeSpan.FromSeconds(2.5); // :1708

    private readonly IWebEngine _engine;
    private readonly IClock _clock;
    private readonly IDebouncer _saveDebouncer;
    private readonly FileStore? _files;
    private readonly List<ClosedTab> _closedTabs = [];
    private Guid? _selectedSpaceId;
    private Guid? _splitTabId;
    private bool _sidebarVisible = true;
    private bool _historyDirty;
    private bool _bookmarksDirty;
    private bool _archiveDirty;

    public BrowserStore(IWebEngine engine, IClock clock, IDebouncer saveDebouncer, Settings settings, FileStore? files = null)
    {
        _engine = engine;
        _clock = clock;
        _saveDebouncer = saveDebouncer;
        Settings = settings;
        _files = files;
    }

    public Settings Settings { get; }
    public ObservableCollection<ProfileState> Profiles { get; } = [];
    public ObservableCollection<SpaceState> Spaces { get; } = [];
    public List<HistoryEntry> AllHistory { get; private set; } = [];
    public ObservableCollection<Bookmark> Bookmarks { get; } = [];
    /// <summary>Oldest first, at most <see cref="ArchiveLimit"/>.</summary>
    public ObservableCollection<ArchivedTab> ArchivedTabs { get; } = [];
    public IReadOnlyList<ClosedTab> ClosedTabs => _closedTabs;

    /// <summary>True when no saved file existed at restore: drives the Welcome Tour.</summary>
    public bool IsNewInstall { get; private set; }

    public Guid? SelectedSpaceId
    {
        get => _selectedSpaceId;
        private set
        {
            if (Set(ref _selectedSpaceId, value))
            {
                OnPropertyChanged(nameof(CurrentSpace));
                OnPropertyChanged(nameof(SelectedTab));
            }
        }
    }

    public Guid? SplitTabId { get => _splitTabId; private set { if (Set(ref _splitTabId, value)) OnPropertyChanged(nameof(SplitTab)); } }
    public bool SidebarVisible { get => _sidebarVisible; set { if (Set(ref _sidebarVisible, value)) ScheduleSave(); } }
    public string? TidyFeedback { get; private set; }

    // ── Derived state (BrowserState.swift:191-288) ─────────────────────────────

    public SpaceState? CurrentSpace => Spaces.FirstOrDefault(s => s.Id == SelectedSpaceId) ?? Spaces.FirstOrDefault();
    public TabState? SelectedTab => CurrentSpace?.SelectedTab;
    public TabState? SplitTab => SplitTabId is Guid id ? CurrentSpace?.AllTabs.FirstOrDefault(t => t.Id == id) : null;
    public IEnumerable<TabState> AllTabs => Spaces.SelectMany(s => s.AllTabs);
    public IEnumerable<TabState> PrivateTabs => Spaces.SelectMany(s => s.PrivateTabs);
    public ProfileState? CurrentProfile => CurrentSpace is { } s ? ProfileFor(s) : null;

    /// <summary>Profiles always has at least one entry after restore; spaces always point at one.</summary>
    public ProfileState ProfileFor(SpaceState space) => Profiles.FirstOrDefault(p => p.Id == space.ProfileId) ?? Profiles[0];
    public IEnumerable<SpaceState> SpacesUsing(ProfileState profile) => Spaces.Where(s => s.ProfileId == profile.Id);
    public SpaceState? SpaceContaining(TabState tab) => Spaces.FirstOrDefault(s => s.AllTabs.Contains(tab));
    public TabState? TabWithId(Guid id) => AllTabs.FirstOrDefault(t => t.Id == id);

    /// <summary>The current profile's history.</summary>
    public IEnumerable<HistoryEntry> History =>
        CurrentProfile is { } p ? AllHistory.Where(h => h.ProfileId == p.Id) : [];

    /// <summary>The selected tab of the current space, or its split partner (BrowserState.swift:285-288).</summary>
    public bool IsVisible(TabState tab)
    {
        var space = CurrentSpace;
        if (space is null) return false;
        return ReferenceEquals(space.SelectedTab, tab) || (SplitTabId == tab.Id && ReferenceEquals(SplitTab, tab));
    }

    // ── Restore and save (BrowserState.swift:316-349, 513-554) ─────────────────

    /// <summary>Loads every file, or starts a fresh "Default" profile and "Personal" space.</summary>
    public void Restore()
    {
        IsNewInstall = _files is null || !_files.HasSavedData;
        var session = _files?.Load(FileStore.SessionFile, SessionJson.DeserializeSession)
                      ?? new SessionRecord { Spaces = [], Favorites = [], SidebarVisible = true };
        Apply(session);
        EnsureDistinctSpaceIcons();
        AllHistory = _files?.Load(FileStore.HistoryFile, SessionJson.DeserializeHistory) ?? [];
        if (Profiles.FirstOrDefault()?.Id is Guid first && AllHistory.Any(h => h.ProfileId is null))
        {
            foreach (var entry in AllHistory.Where(h => h.ProfileId is null)) entry.ProfileId = first;
            _historyDirty = true;
        }
        SpaceState.Replace(Bookmarks, _files?.Load(FileStore.BookmarksFile, SessionJson.DeserializeBookmarks) ?? []);
        SpaceState.Replace(ArchivedTabs, _files?.Load(FileStore.ArchiveFile, SessionJson.DeserializeArchive) ?? []);
    }

    /// <summary>Replaces all profiles and spaces with a session (normalised first).</summary>
    public void Apply(SessionRecord session)
    {
        var normalized = session.Normalized();
        var now = _clock.Now;
        SpaceState.Replace(Profiles, (normalized.Profiles ?? []).Select(p => new ProfileState(p.Id, p.Name, p.ArcProfile)));
        SpaceState.Replace(Spaces, normalized.Spaces.Select(s => SpaceState.FromRecord(s, now)));
        SelectedSpaceId = normalized.SelectedSpaceId;
        _sidebarVisible = normalized.SidebarVisible;
        OnPropertyChanged(nameof(SidebarVisible));
    }

    /// <summary>What session.json holds. Legacy top-level favorites are written empty for older Mac builds.</summary>
    public SessionRecord SessionRecord() => new()
    {
        Version = Models.SessionRecord.CurrentVersion,
        Profiles = Profiles.Select(p => p.ToRecord()).ToList(),
        Spaces = Spaces.Select(s => s.ToRecord(TabRecordFor)).ToList(),
        SelectedSpaceId = SelectedSpaceId,
        Favorites = [],
        SidebarVisible = SidebarVisible,
    };

    private TabRecord TabRecordFor(TabState tab)
    {
        if (!tab.IsAwake) return tab.ToRecord();
        var (url, state) = _engine.LiveState(tab);
        return tab.ToRecord(url, state);
    }

    public void ScheduleSave()
    {
        if (_files is null) return;
        _saveDebouncer.Schedule(SaveDebounce, () => SaveNow(synchronously: false));
    }

    /// <summary>Writes session.json always, and the other files only when changed. Call synchronously on exit.</summary>
    public void SaveNow(bool synchronously = true)
    {
        _saveDebouncer.Cancel();
        if (_files is null) return;
        var writes = new List<(string Name, string Json)> { (FileStore.SessionFile, SessionJson.Serialize(SessionRecord())) };
        if (_historyDirty) { _historyDirty = false; writes.Add((FileStore.HistoryFile, SessionJson.Serialize(AllHistory.ToList()))); }
        if (_bookmarksDirty) { _bookmarksDirty = false; writes.Add((FileStore.BookmarksFile, SessionJson.Serialize(Bookmarks.ToList()))); }
        if (_archiveDirty) { _archiveDirty = false; writes.Add((FileStore.ArchiveFile, SessionJson.Serialize(ArchivedTabs.ToList()))); }
        if (synchronously)
        {
            foreach (var (name, json) in writes) _files.Save(name, json);
        }
        else
        {
            // Serialised above on the UI thread; written in order off it.
            var files = _files;
            _ = Task.Run(async () =>
            {
                foreach (var (name, json) in writes) await files.SaveAsync(name, json).ConfigureAwait(false);
            });
        }
    }

    // ── Waking and sleeping (BrowserState.swift:633-680) ───────────────────────

    public void Wake(TabState tab)
    {
        tab.LastActive = _clock.Now;
        if (tab.IsAwake) return;
        var space = SpaceContaining(tab);
        if (space is null) return;
        WakeRequest request;
        if (tab.SavedInteractionState is { } saved)
        {
            tab.SavedInteractionState = null;
            request = new WakeRequest(saved, null, null);
        }
        else
        {
            request = new WakeRequest(null, tab.Url, tab.Url is not null && tab.ScrollY > 0 ? tab.ScrollY : null);
            tab.AdoptsRedirectedPinnedUrl = tab.Url is not null && tab.IsPinned && !tab.HasLeftPinnedUrl;
        }
        _engine.Attach(tab, ProfileFor(space), tab.IsPrivate, request);
        tab.IsAwake = true;
        tab.SleptAt = null;
    }

    private void Detach(TabState tab)
    {
        if (!tab.IsAwake) return;
        _engine.Detach(tab);
        tab.IsAwake = false;
        tab.IsLoading = false;
        tab.Progress = 0;
        tab.SleptAt = _clock.Now;
    }

    /// <summary>
    /// Destroys a background tab's web view, keeping its URL, scroll and session state. Never
    /// sleeps private or visible tabs or tabs the engine says are busy (BrowserState.swift:655-667).
    /// </summary>
    public async Task<bool> SleepTabAsync(TabState tab)
    {
        if (tab.IsPrivate || !tab.IsAwake || IsVisible(tab)) return false;
        if (tab.ActiveDownloads > 0 || !await _engine.CanSleepAsync(tab).ConfigureAwait(true)) return false;
        var capture = await _engine.CaptureForSleepAsync(tab).ConfigureAwait(true);
        // The tab may have been selected or started a download while we waited.
        if (!tab.IsAwake || IsVisible(tab) || tab.ActiveDownloads > 0) return false;
        if (capture.ScrollY is double y) tab.ScrollY = y;
        tab.SavedInteractionState = capture.InteractionState;
        Detach(tab);
        return true;
    }

    // ── Tabs (BrowserState.swift:744-1041) ─────────────────────────────────────

    public void Select(TabState tab)
    {
        var space = SpaceContaining(tab);
        if (space is null) return;
        var previous = SelectedTab;
        if (previous is not null && !ReferenceEquals(previous, tab))
        {
            previous.LastActive = _clock.Now;
            if (previous.IsAwake) _engine.CaptureSnapshot(previous);
        }
        if (SelectedSpaceId != space.Id)
        {
            SelectedSpaceId = space.Id;
            SplitTabId = null;
        }
        if (SplitTabId == tab.Id)
        {
            // Selecting the split partner swaps the panes' roles.
            SplitTabId = previous is not null && !ReferenceEquals(previous, tab) ? previous.Id : null;
        }
        space.SelectedTabId = tab.Id;
        OnPropertyChanged(nameof(SelectedTab));
        Wake(tab);
        ScheduleSave();
    }

    /// <summary>A new Today tab goes to the top of the list (BrowserState.swift:778-790).</summary>
    public TabState? NewTab(string? url, SpaceState? target = null, bool select = true)
    {
        var space = target ?? CurrentSpace;
        if (space is null) return null;
        var host = UrlRules.Host(url);
        var tab = new TabState(Guid.NewGuid(), url, host.Length > 0 ? host : "New Tab", _clock.Now);
        space.Tabs.Insert(0, tab);
        if (select && ReferenceEquals(space, CurrentSpace)) Select(tab);
        else Wake(tab);
        ScheduleSave();
        return tab;
    }

    /// <summary>A link opened from a tab. A link from a private tab stays private.</summary>
    public TabState? OpenInNewTab(string url, TabState opener, bool select)
    {
        var space = SpaceContaining(opener);
        return opener.IsPrivate ? NewPrivateTab(url, space, select) : NewTab(url, space, select);
    }

    public void Open(string url, bool inNewTab)
    {
        if (inNewTab || SelectedTab is null) NewTab(url);
        else Load(url, SelectedTab);
    }

    public void Load(string url, TabState tab)
    {
        tab.Url = url;
        tab.SavedInteractionState = null;
        tab.ScrollY = 0;
        if (tab.IsAwake)
        {
            _engine.Navigate(tab, url);
        }
        else
        {
            _engine.ClearSnapshot(tab);
            Wake(tab);
        }
    }

    /// <summary>Ctrl+W: a pinned tab is unloaded rather than removed; Today tabs close (BrowserState.swift:852-861).</summary>
    public void CloseSelectedTab()
    {
        if (SelectedTab is not { } tab) return;
        if (tab.IsPinned) UnloadTab(tab);
        else CloseTab(tab);
    }

    public void CloseTab(TabState tab, ClosedReason reason = ClosedReason.Closed)
    {
        var space = SpaceContaining(tab);
        if (space is null) return;
        if (tab.IsPrivate)
        {
            ClosePrivateTab(tab, space);
            return;
        }
        RecordClosed(tab, space, reason);
        var wasSelected = space.SelectedTabId == tab.Id;
        if (SplitTabId == tab.Id) SplitTabId = null;
        var nextIndex = 0;
        if (tab.IsPinned)
        {
            var index = Math.Max(0, space.PinnedTabs.IndexOf(tab));
            PushClosed(new ClosedTab(TabRecordFor(tab), space.Id, index, Pinned: true));
            space.PinnedTabs.Remove(tab);
        }
        else
        {
            var index = Math.Max(0, space.Tabs.IndexOf(tab));
            nextIndex = index;
            PushClosed(new ClosedTab(TabRecordFor(tab), space.Id, index, Pinned: false));
            space.Tabs.Remove(tab);
        }
        Detach(tab);
        if (wasSelected) SelectNextTab(space, nextIndex);
        ScheduleSave();
    }

    private void PushClosed(ClosedTab closed)
    {
        _closedTabs.Add(closed);
        if (_closedTabs.Count > ReopenStackLimit) _closedTabs.RemoveRange(0, _closedTabs.Count - ReopenStackLimit);
    }

    private void SelectNextTab(SpaceState space, int nearIndex)
    {
        space.SelectedTabId = null;
        OnPropertyChanged(nameof(SelectedTab));
        if (space.Tabs.Count > 0) Select(space.Tabs[Math.Min(nearIndex, space.Tabs.Count - 1)]);
    }

    /// <summary>Ctrl+Shift+N. Goes at the end of the space's Private group; null URL shows the private start page.</summary>
    public TabState? NewPrivateTab(string? url = null, SpaceState? target = null, bool select = true)
    {
        var space = target ?? CurrentSpace;
        if (space is null) return null;
        var host = UrlRules.Host(url);
        var tab = new TabState(Guid.NewGuid(), url, host.Length > 0 ? host : "Private Tab", _clock.Now, isPrivate: true);
        space.PrivateTabs.Add(tab);
        if (select && ReferenceEquals(space, CurrentSpace)) Select(tab);
        else Wake(tab);
        return tab;
    }

    /// <summary>No Archive entry, nothing to reopen. The last private tab takes the private data with it.</summary>
    private void ClosePrivateTab(TabState tab, SpaceState space)
    {
        var wasSelected = space.SelectedTabId == tab.Id;
        var index = Math.Max(0, space.PrivateTabs.IndexOf(tab));
        if (SplitTabId == tab.Id) SplitTabId = null;
        space.PrivateTabs.Remove(tab);
        Detach(tab);
        ReleasePrivateDataIfUnused();
        if (!wasSelected) return;
        space.SelectedTabId = null;
        OnPropertyChanged(nameof(SelectedTab));
        var next = space.PrivateTabs.Count == 0
            ? space.Tabs.FirstOrDefault()
            : space.PrivateTabs[Math.Min(index, space.PrivateTabs.Count - 1)];
        if (next is null) return;
        if (ReferenceEquals(space, CurrentSpace)) Select(next);
        else space.SelectedTabId = next.Id;
    }

    public void CloseAllPrivateTabs()
    {
        foreach (var space in Spaces.Where(s => s.PrivateTabs.Count > 0).ToList())
        {
            var closing = space.PrivateTabs.ToList();
            var selectedWasPrivate = closing.Any(t => t.Id == space.SelectedTabId);
            foreach (var tab in closing)
            {
                if (SplitTabId == tab.Id) SplitTabId = null;
                Detach(tab);
            }
            space.PrivateTabs.Clear();
            if (selectedWasPrivate)
            {
                space.SelectedTabId = null;
                if (ReferenceEquals(space, CurrentSpace) && (space.Tabs.FirstOrDefault() ?? space.PinnedTabs.FirstOrDefault()) is { } next)
                {
                    Select(next);
                }
            }
        }
        OnPropertyChanged(nameof(SelectedTab));
        _engine.ReleasePrivateData();
    }

    private void ReleasePrivateDataIfUnused()
    {
        if (!PrivateTabs.Any()) _engine.ReleasePrivateData();
    }

    /// <summary>
    /// Frees a pinned tab's web view but keeps it pinned. A tab that wandered off its pinned
    /// URL goes back there (BrowserState.swift:970-990).
    /// </summary>
    public void UnloadTab(TabState tab)
    {
        var space = SpaceContaining(tab);
        if (space is null) return;
        var wasSelected = space.SelectedTabId == tab.Id;
        if (SplitTabId == tab.Id) SplitTabId = null;
        Detach(tab);
        _engine.ClearSnapshot(tab);
        if (tab.HasLeftPinnedUrl && tab.PinnedUrl is { } home)
        {
            tab.Url = home;
            tab.Title = UrlRules.Host(home);
            tab.SavedInteractionState = null;
            tab.ScrollY = 0;
            tab.Zoom = UrlRules.SiteHost(home) is { } h ? Settings.SiteZoom(h) ?? tab.Zoom : tab.Zoom;
        }
        if (wasSelected) SelectNextTab(space, 0);
        ScheduleSave();
    }

    /// <summary>"Clear": archives every Today tab of the space (BrowserState.swift:999-1012).</summary>
    public void ClearUnpinnedTabs(SpaceState space)
    {
        var selectedWasUnpinned = space.Tabs.Any(t => t.Id == space.SelectedTabId);
        var index = 0;
        foreach (var tab in space.Tabs.ToList())
        {
            RecordClosed(tab, space, ClosedReason.Cleared);
            PushClosed(new ClosedTab(TabRecordFor(tab), space.Id, index++, Pinned: false));
            if (SplitTabId == tab.Id) SplitTabId = null;
            Detach(tab);
        }
        space.Tabs.Clear();
        if (selectedWasUnpinned)
        {
            space.SelectedTabId = null;
            OnPropertyChanged(nameof(SelectedTab));
        }
        ScheduleSave();
    }

    /// <summary>Reopens the last closed tab where it was, and takes it back out of the Archive.</summary>
    public void ReopenClosedTab()
    {
        if (_closedTabs.Count == 0) return;
        var closed = _closedTabs[^1];
        _closedTabs.RemoveAt(_closedTabs.Count - 1);
        foreach (var item in ArchivedTabs.Where(a => a.TabId == closed.Record.Id).ToList())
        {
            ArchivedTabs.Remove(item);
            _archiveDirty = true;
        }
        var space = Spaces.FirstOrDefault(s => s.Id == closed.SpaceId) ?? CurrentSpace;
        if (space is null) return;
        var tab = TabState.FromRecord(closed.Record, closed.Pinned, _clock.Now);
        if (closed.Pinned) space.PinnedTabs.Insert(Math.Min(closed.Index, space.PinnedTabs.Count), tab);
        else space.Tabs.Insert(Math.Min(closed.Index, space.Tabs.Count), tab);
        Select(tab);
        ScheduleSave();
    }

    public void Duplicate(TabState tab)
    {
        if (tab.Url is null) return;
        var space = SpaceContaining(tab);
        var copy = tab.IsPrivate ? NewPrivateTab(tab.Url, space) : NewTab(tab.Url, space);
        if (copy is null) return;
        copy.CustomIcon = tab.CustomIcon;
        copy.CustomIconColor = tab.CustomIconColor;
        copy.CustomTitle = tab.CustomTitle;
        ScheduleSave();
    }

    /// <summary>Empty or whitespace restores the page title.</summary>
    public void Rename(TabState tab, string? name)
    {
        var trimmed = name?.Trim();
        tab.CustomTitle = string.IsNullOrEmpty(trimmed) ? null : trimmed;
        ScheduleSave();
    }

    /// <summary>
    /// Sets a tab's icon and also the icon of the space's favorites for the same page
    /// (BrowserState.swift:1094-1110). Saved immediately: icon changes are rare and deliberate.
    /// </summary>
    public void SetCustomIcon(TabState tab, string? icon, string? color)
    {
        var trimmed = icon?.Trim();
        var value = string.IsNullOrEmpty(trimmed) ? null : trimmed;
        var tint = value is not null && Icons.IsSymbol(value) ? color : null;
        tab.CustomIcon = value;
        tab.CustomIconColor = tint;
        if (tab.Url is { } url && SpaceContaining(tab) is { } space)
        {
            for (var i = 0; i < space.Favorites.Count; i++)
            {
                if (!FavoriteMatch.Matches(space.Favorites[i].Url, url)) continue;
                var updated = space.Favorites[i].Clone();
                updated.CustomIcon = value;
                updated.CustomIconColor = tint;
                space.Favorites[i] = updated;
            }
        }
        SaveNow(synchronously: false);
    }

    public void TogglePin(TabState tab)
    {
        if (tab.IsPrivate || SpaceContaining(tab) is not { } space) return;
        if (tab.IsPinned)
        {
            space.PinnedTabs.Remove(tab);
            tab.IsPinned = false;
            tab.Folder = null;
            space.Tabs.Insert(0, tab);
        }
        else
        {
            space.Tabs.Remove(tab);
            tab.IsPinned = true;
            tab.PinnedUrl = tab.Url;
            space.PinnedTabs.Add(tab);
        }
        ScheduleSave();
    }

    /// <summary>Takes a pinned tab back to the page it was pinned on.</summary>
    public void ResetPinnedTab(TabState tab)
    {
        if (!tab.IsPinned || tab.PinnedUrl is not { } home) return;
        if (ReferenceEquals(SpaceContaining(tab), CurrentSpace) && !ReferenceEquals(SelectedTab, tab) && SplitTabId != tab.Id)
        {
            Select(tab);
        }
        tab.AdoptsRedirectedPinnedUrl = true;
        Load(home, tab);
        ScheduleSave();
    }

    public void SetPinnedUrlToCurrentPage(TabState tab)
    {
        if (!tab.IsPinned || tab.Url is null) return;
        tab.PinnedUrl = tab.Url;
        ScheduleSave();
    }

    /// <summary>Called by the engine when a pinned tab that adopts redirects lands on a new URL.</summary>
    public void PinnedTabRedirected(TabState tab, string finalUrl)
    {
        if (!tab.AdoptsRedirectedPinnedUrl) return;
        tab.AdoptsRedirectedPinnedUrl = false;
        if (tab.IsPinned) tab.PinnedUrl = finalUrl;
        ScheduleSave();
    }

    /// <summary>Puts a pinned tab into a folder (null removes it from its folder).</summary>
    public void SetFolder(TabState tab, string? folder)
    {
        if (!tab.IsPinned) return;
        var trimmed = folder?.Trim();
        tab.Folder = string.IsNullOrEmpty(trimmed) ? null : trimmed;
        ScheduleSave();
    }

    public void RenameFolder(SpaceState space, string from, string to)
    {
        var trimmed = to.Trim();
        if (trimmed.Length == 0) return;
        foreach (var tab in space.PinnedTabs.Where(t => t.Folder == from)) tab.Folder = trimmed;
        ScheduleSave();
    }

    /// <summary>
    /// The single entry point for drag and drop and "Move to Space": reorders within a section,
    /// pins or unpins by dropping into the other section, and moves across spaces. A null
    /// anchor appends to the end of the destination section (BrowserState.swift:1169-1209).
    /// </summary>
    public void MoveTab(TabState tab, SpaceState target, bool pinned, TabState? before)
    {
        if (ReferenceEquals(before, tab) || tab.IsPrivate || SpaceContaining(tab) is not { } source) return;
        var crossSpace = !ReferenceEquals(source, target);
        var wasSelected = source.SelectedTabId == tab.Id;

        if (crossSpace)
        {
            if (SplitTabId == tab.Id) SplitTabId = null;
            if (source.ProfileId != target.ProfileId && tab.IsAwake)
            {
                // A different profile means different website data: the view is recreated later.
                var (_, state) = _engine.LiveState(tab);
                if (state is not null) tab.SavedInteractionState = state;
                Detach(tab);
            }
        }

        source.PinnedTabs.Remove(tab);
        source.Tabs.Remove(tab);

        var wasPinned = tab.IsPinned;
        tab.IsPinned = pinned;
        if (pinned && !wasPinned) tab.PinnedUrl = tab.Url;
        tab.Folder = pinned ? before?.Folder : null;

        var list = pinned ? target.PinnedTabs : target.Tabs;
        var index = before is not null && list.IndexOf(before) is >= 0 and var i ? i : list.Count;
        list.Insert(index, tab);

        if (crossSpace && wasSelected)
        {
            source.SelectedTabId = null;
            if (ReferenceEquals(source, CurrentSpace) && (source.Tabs.FirstOrDefault() ?? source.PinnedTabs.FirstOrDefault()) is { } next)
            {
                Select(next);
            }
            OnPropertyChanged(nameof(SelectedTab));
        }
        ScheduleSave();
    }

    public void MoveTab(TabState tab, SpaceState target) => MoveTab(tab, target, pinned: false, before: null);

    /// <summary>Ctrl+Tab order: pinned, Today, private (BrowserState.swift:1304-1311).</summary>
    public void SelectAdjacentTab(int offset)
    {
        if (CurrentSpace is not { } space) return;
        var ordered = space.AllTabs.ToList();
        if (ordered.Count == 0) return;
        var current = Math.Max(0, ordered.FindIndex(t => t.Id == space.SelectedTabId));
        Select(ordered[((current + offset) % ordered.Count + ordered.Count) % ordered.Count]);
    }

    /// <summary>Ctrl+1…8 select by position; Ctrl+9 always selects the last tab.</summary>
    public void SelectTabAtIndex(int index)
    {
        if (CurrentSpace is not { } space) return;
        var ordered = space.AllTabs.ToList();
        if (ordered.Count == 0) return;
        Select(ordered[index >= 8 ? ordered.Count - 1 : Math.Min(index, ordered.Count - 1)]);
    }

    // ── Favorites and bookmarks (BrowserState.swift:1322-1426) ─────────────────

    public void AddToFavorites(TabState tab, int? index = null, SpaceState? target = null)
    {
        if (tab.IsPrivate || tab.Url is null) return;
        AddFavorite(new Bookmark { Title = tab.DisplayTitle, Url = tab.Url, CustomIcon = tab.CustomIcon, CustomIconColor = tab.CustomIconColor },
                    index, target);
    }

    /// <summary>Adds to one space only. If the page is already a favorite, a drop moves it; "Add to Favorites" changes nothing.</summary>
    public void AddFavorite(Bookmark bookmark, int? index, SpaceState? target = null)
    {
        var space = target ?? CurrentSpace;
        if (space is null) return;
        var item = bookmark;
        var position = index ?? space.Favorites.Count;
        var existing = IndexWhere(space.Favorites, f => FavoriteMatch.Matches(f.Url, bookmark.Url));
        if (existing >= 0)
        {
            if (index is null) return;
            item = space.Favorites[existing];
            space.Favorites.RemoveAt(existing);
            if (existing < position) position--;
        }
        space.Favorites.Insert(Math.Clamp(position, 0, space.Favorites.Count), item);
        ScheduleSave();
    }

    public SpaceState? SpaceOwningFavorite(Guid id) => Spaces.FirstOrDefault(s => s.Favorites.Any(f => f.Id == id));

    /// <summary>Reorders within a space, or moves into <paramref name="target"/>. A null anchor moves to the end.</summary>
    public void MoveFavorite(Bookmark favorite, Bookmark? before, SpaceState? target = null)
    {
        if (before?.Id == favorite.Id || SpaceOwningFavorite(favorite.Id) is not { } source) return;
        var from = IndexWhere(source.Favorites, f => f.Id == favorite.Id);
        var space = target ?? source;
        var item = source.Favorites[from];
        source.Favorites.RemoveAt(from);
        if (!ReferenceEquals(space, source) && space.Favorites.Any(f => f.Url == item.Url))
        {
            // The target space already has this page; keep its favorite.
            ScheduleSave();
            return;
        }
        var index = before is not null && IndexWhere(space.Favorites, f => f.Id == before.Id) is >= 0 and var i ? i : space.Favorites.Count;
        space.Favorites.Insert(index, item);
        ScheduleSave();
    }

    public void RemoveFavorite(Bookmark favorite)
    {
        if (SpaceOwningFavorite(favorite.Id) is not { } space) return;
        var index = IndexWhere(space.Favorites, f => f.Id == favorite.Id);
        space.Favorites.RemoveAt(index);
        ScheduleSave();
    }

    /// <summary>
    /// Clicking a favorite navigates the current tab: no tab is created. Only an empty space
    /// opens a new one (BrowserState.swift:1388-1398).
    /// </summary>
    public void OpenFavorite(Bookmark favorite)
    {
        if (SelectedTab is { } tab)
        {
            Load(favorite.Url, tab);
            ScheduleSave();
        }
        else if (NewTab(favorite.Url) is { } created)
        {
            created.CustomIcon = favorite.CustomIcon;
            created.CustomIconColor = favorite.CustomIconColor;
        }
    }

    public void OpenFavoriteInNewTab(Bookmark favorite)
    {
        if (NewTab(favorite.Url) is { } tab)
        {
            tab.CustomIcon = favorite.CustomIcon;
            tab.CustomIconColor = favorite.CustomIconColor;
        }
        ScheduleSave();
    }

    /// <summary>True while the selected tab shows this favorite's page; nothing is stored.</summary>
    public bool IsFavoriteActive(Bookmark favorite) => FavoriteMatch.Matches(favorite.Url, SelectedTab?.Url);

    /// <summary>Adds bookmarks whose URL is not yet known; returns how many were added.</summary>
    public int AddBookmarks(IEnumerable<Bookmark> items)
    {
        var known = Bookmarks.Select(b => b.Url).ToHashSet(StringComparer.Ordinal);
        var added = 0;
        foreach (var item in items.Where(i => known.Add(i.Url)))
        {
            Bookmarks.Add(item);
            added++;
        }
        if (added > 0)
        {
            _bookmarksDirty = true;
            ScheduleSave();
        }
        return added;
    }

    public void RemoveBookmark(Bookmark bookmark)
    {
        var index = IndexWhere(Bookmarks, b => b.Id == bookmark.Id);
        if (index >= 0) Bookmarks.RemoveAt(index);
        _bookmarksDirty = true;
        ScheduleSave();
    }

    // ── History (BrowserState.swift:1428-1491) ─────────────────────────────────

    /// <summary>
    /// Records a visit in the tab's profile. A visit to the same URL within 60 s of that
    /// profile's last entry only updates its title. Private tabs record nothing.
    /// </summary>
    public void RecordHistory(string url, string title, TabState tab)
    {
        if (tab.IsPrivate || SpaceContaining(tab) is not { } space) return;
        var profileId = ProfileFor(space).Id;
        var now = _clock.Now;
        var last = AllHistory.FindLastIndex(h => h.ProfileId == profileId);
        if (last >= 0 && AllHistory[last].Url == url && now - AllHistory[last].Date < HistoryMergeWindow)
        {
            if (title.Length > 0 && AllHistory[last].Title != title)
            {
                AllHistory[last].Title = title;
                _historyDirty = true;
            }
            return;
        }
        AllHistory.Add(new HistoryEntry { Url = url, Title = title, Date = now, ProfileId = profileId });
        if (AllHistory.Count > HistoryLimit) AllHistory.RemoveRange(0, AllHistory.Count - HistoryLimit);
        _historyDirty = true;
        ScheduleSave();
    }

    /// <summary>Adds imported entries, de-duplicated by (profile, URL, whole second); returns how many were new.</summary>
    public int MergeHistory(IEnumerable<HistoryEntry> entries)
    {
        static string Key(HistoryEntry e) =>
            $"{e.ProfileId?.ToString("D").ToUpperInvariant()}|{e.Url}|{(long)Math.Floor(e.Date.ToUnixTimeMilliseconds() / 1000.0)}";
        var known = AllHistory.Select(Key).ToHashSet(StringComparer.Ordinal);
        var added = entries.Where(e => known.Add(Key(e))).ToList();
        if (added.Count == 0) return 0;
        var merged = AllHistory.Concat(added).OrderBy(e => e.Date).ToList();
        if (merged.Count > HistoryLimit) merged.RemoveRange(0, merged.Count - HistoryLimit);
        AllHistory = merged;
        _historyDirty = true;
        ScheduleSave();
        return added.Count;
    }

    /// <summary>Clears the current profile's history only.</summary>
    public void ClearHistory()
    {
        if (CurrentProfile is { } profile) RemoveHistory(profile.Id);
    }

    public void RemoveHistory(IReadOnlySet<Guid> ids)
    {
        if (ids.Count == 0) return;
        AllHistory.RemoveAll(h => ids.Contains(h.Id));
        _historyDirty = true;
        ScheduleSave();
    }

    private void RemoveHistory(Guid profileId)
    {
        AllHistory.RemoveAll(h => h.ProfileId == profileId);
        _historyDirty = true;
        ScheduleSave();
    }

    // ── Spaces (BrowserState.swift:1493-1550, 1631-1640, 1716-1769) ───────────

    public void SelectSpace(SpaceState space)
    {
        if (space.Id == SelectedSpaceId) return;
        if (SelectedTab is { } previous)
        {
            previous.LastActive = _clock.Now;
            if (previous.IsAwake) _engine.CaptureSnapshot(previous);
        }
        SplitTabId = null;
        SelectedSpaceId = space.Id;
        if (space.SelectedTab is { } tab) Wake(tab);
        ScheduleSave();
    }

    public void SelectSpaceAtIndex(int index)
    {
        if (index >= 0 && index < Spaces.Count) SelectSpace(Spaces[index]);
    }

    /// <summary>Moves to the neighbouring space; false at either end.</summary>
    public bool SelectAdjacentSpace(int offset)
    {
        var current = CurrentSpace is { } s ? Spaces.IndexOf(s) : -1;
        var next = current + offset;
        if (current < 0 || next < 0 || next >= Spaces.Count) return false;
        SelectSpace(Spaces[next]);
        return true;
    }

    /// <summary>The first default icon no space uses yet.</summary>
    public string NextSpaceIcon()
    {
        var used = Spaces.Select(s => s.Icon).ToHashSet(StringComparer.Ordinal);
        return SpaceDefaults.Icons.FirstOrDefault(i => !used.Contains(i)) ?? SpaceDefaults.Icons[Spaces.Count % SpaceDefaults.Icons.Count];
    }

    /// <summary>Colour for a new space: palette[count % paletteCount].</summary>
    public string NextSpaceColor() => SpaceDefaults.Palette[Spaces.Count % SpaceDefaults.Palette.Count];

    public void EnsureDistinctSpaceIcons()
    {
        foreach (var space in Spaces.Where(s => SpaceDefaults.GenericIcons.Contains(s.Icon)).ToList())
        {
            space.Icon = NextSpaceIcon();
        }
    }

    public SpaceState AddSpace(string name, string colorHex, string icon, ProfileState profile)
    {
        var space = new SpaceState(Guid.NewGuid(), name, colorHex, icon, profile.Id);
        Spaces.Add(space);
        SelectSpace(space);
        ScheduleSave();
        return space;
    }

    public void UpdateSpace(SpaceState space, string name, string colorHex, string icon, ProfileState profile)
    {
        space.Name = name;
        space.ColorHex = colorHex;
        space.Icon = icon;
        SetProfile(profile, space);
        ScheduleSave();
    }

    /// <summary>Moves a space to another profile: its tabs unload and reload under the new profile's data.</summary>
    public void SetProfile(ProfileState profile, SpaceState space)
    {
        if (space.ProfileId == profile.Id || !Profiles.Contains(profile)) return;
        foreach (var tab in space.AllTabs.Where(t => !t.IsPrivate).ToList())
        {
            if (tab.IsAwake && _engine.LiveState(tab).Url is { } liveUrl) tab.Url = liveUrl;
            // Session state belongs to the old profile's pages; start fresh from the URL.
            tab.SavedInteractionState = null;
            _engine.ClearSnapshot(tab);
            Detach(tab);
        }
        space.ProfileId = profile.Id;
        if (ReferenceEquals(space, CurrentSpace))
        {
            if (space.SelectedTab is { } selected) Wake(selected);
            if (SplitTab is { } split) Wake(split);
        }
        ScheduleSave();
    }

    /// <summary>Needs at least two spaces. Tabs close without being archived; the profile and its data stay.</summary>
    public void DeleteSpace(SpaceState space)
    {
        var index = Spaces.IndexOf(space);
        if (Spaces.Count <= 1 || index < 0) return;
        var wasCurrent = ReferenceEquals(CurrentSpace, space);
        foreach (var tab in space.AllTabs.ToList()) Detach(tab);
        Spaces.RemoveAt(index);
        ReleasePrivateDataIfUnused();
        if (wasCurrent)
        {
            SelectedSpaceId = null;
            SelectSpace(Spaces[Math.Max(0, index - 1)]);
        }
        ScheduleSave();
    }

    // ── Archive (BrowserState.swift:1552-1628) ────────────────────────────────

    /// <summary>The archive limit from settings; null = never.</summary>
    public TimeSpan? ArchiveAfter => Settings.ArchiveAfterHours > 0 ? TimeSpan.FromHours(Settings.ArchiveAfterHours) : null;

    /// <summary>
    /// Today tabs unused for the configured time move to the Archive with reason "inactive".
    /// Visible tabs and tabs with downloads are left alone. Runs at start-up and on every sleep
    /// sweep (State/TabSleepManager.swift:85-86).
    /// </summary>
    public int ArchiveStaleTodayTabs()
    {
        if (ArchiveAfter is not { } limit) return 0;
        var now = _clock.Now;
        var count = 0;
        foreach (var space in Spaces)
        {
            var stale = space.Tabs.Where(t => !IsVisible(t) && t.ActiveDownloads == 0 && now - t.LastActive >= limit).ToList();
            foreach (var tab in stale)
            {
                RecordClosed(tab, space, ClosedReason.Inactive, now);
                if (space.SelectedTabId == tab.Id) space.SelectedTabId = null;
                Detach(tab);
                space.Tabs.Remove(tab);
                count++;
            }
        }
        if (count > 0)
        {
            _archiveDirty = true;
            OnPropertyChanged(nameof(SelectedTab));
            ScheduleSave();
        }
        return count;
    }

    public void ArchiveTab(TabState tab) => CloseTab(tab, ClosedReason.Archived);

    /// <summary>
    /// The one place a closed tab becomes an Archive entry. Closing the same tab again replaces
    /// its entry. Private and blank tabs are never archived (BrowserState.swift:1596-1608).
    /// </summary>
    public void RecordClosed(TabState tab, SpaceState space, ClosedReason reason, DateTimeOffset? at = null)
    {
        if (tab.IsPrivate || !UrlRules.IsArchivable(tab.Url)) return;
        foreach (var old in ArchivedTabs.Where(a => a.TabId == tab.Id).ToList()) ArchivedTabs.Remove(old);
        ArchivedTabs.Add(new ArchivedTab
        {
            Title = tab.DisplayTitle,
            Url = tab.Url!,
            FaviconUrl = tab.FaviconUrl,
            SpaceName = space.Name,
            ArchivedAt = at ?? _clock.Now,
            CustomIcon = tab.CustomIcon,
            CustomIconColor = tab.CustomIconColor,
            CustomTitle = tab.CustomTitle,
            TabId = tab.Id,
            SpaceId = space.Id,
            Reason = reason,
            WasPinned = tab.IsPinned,
        });
        while (ArchivedTabs.Count > ArchiveLimit) ArchivedTabs.RemoveAt(0);
        _archiveDirty = true;
        ScheduleSave();
    }

    /// <summary>Reopens in the space it came from (else the current one) and re-pins it if it was pinned.</summary>
    public void RestoreArchived(ArchivedTab item)
    {
        ArchivedTabs.Remove(item);
        _archiveDirty = true;
        var target = Spaces.FirstOrDefault(s => s.Id == item.SpaceId) ?? CurrentSpace;
        if (NewTab(item.Url, target) is { } tab)
        {
            tab.CustomIcon = item.CustomIcon;
            tab.CustomIconColor = item.CustomIconColor;
            tab.CustomTitle = item.CustomTitle;
            if (item.WasPinned == true && !tab.IsPinned) TogglePin(tab);
        }
        ScheduleSave();
    }

    public void ClearArchive()
    {
        ArchivedTabs.Clear();
        _archiveDirty = true;
        ScheduleSave();
    }

    // ── Tidy (BrowserState.swift:1659-1713) ───────────────────────────────────

    /// <summary>
    /// For one space: duplicate Today tabs (same URL without fragment) are archived as "tidied",
    /// keeping the selected one (else the first), never the split partner or a downloading tab.
    /// The rest is then grouped by host, in first-appearance order.
    /// </summary>
    public TidyResult TidyTabs(SpaceState space)
    {
        var keeperByPage = new Dictionary<string, TabState>(StringComparer.Ordinal);
        foreach (var tab in space.Tabs)
        {
            if (UrlRules.PageKey(tab.Url) is not { } key) continue;
            if (!keeperByPage.ContainsKey(key) || tab.Id == space.SelectedTabId) keeperByPage[key] = tab;
        }
        var duplicates = space.Tabs.Where(t =>
            UrlRules.PageKey(t.Url) is { } key && keeperByPage.TryGetValue(key, out var keeper) && !ReferenceEquals(keeper, t)
            && t.Id != SplitTabId && t.ActiveDownloads == 0).ToList();
        foreach (var tab in duplicates) CloseTab(tab, ClosedReason.Tidied);

        var order = new List<string>();
        var groups = new Dictionary<string, List<TabState>>(StringComparer.Ordinal);
        foreach (var tab in space.Tabs)
        {
            var key = UrlRules.Host(tab.Url);
            if (!groups.TryGetValue(key, out var group))
            {
                group = [];
                groups[key] = group;
                order.Add(key);
            }
            group.Add(tab);
        }
        var regrouped = order.SelectMany(k => groups[k]).ToList();
        var changed = !regrouped.Select(t => t.Id).SequenceEqual(space.Tabs.Select(t => t.Id));
        if (changed) SpaceState.Replace(space.Tabs, regrouped);
        ScheduleSave();
        return new TidyResult(duplicates.Count, changed);
    }

    /// <summary>Runs Tidy and shows its message for 2.5 s; the UI clears it with <see cref="ClearTidyFeedback"/>.</summary>
    public TidyResult TidyAndReport(SpaceState space)
    {
        var result = TidyTabs(space);
        TidyFeedback = result.Message;
        OnPropertyChanged(nameof(TidyFeedback));
        return result;
    }

    public void ClearTidyFeedback()
    {
        TidyFeedback = null;
        OnPropertyChanged(nameof(TidyFeedback));
    }

    // ── Profiles (BrowserState.swift:1771-1853) ───────────────────────────────

    public ProfileState AddProfile(string name)
    {
        var trimmed = name.Trim();
        var profile = new ProfileState(Guid.NewGuid(), trimmed.Length == 0 ? $"Profile {Profiles.Count + 1}" : trimmed);
        Profiles.Add(profile);
        ScheduleSave();
        return profile;
    }

    public void RenameProfile(ProfileState profile, string name)
    {
        var trimmed = name.Trim();
        if (trimmed.Length == 0) return;
        profile.Name = trimmed;
        ScheduleSave();
    }

    /// <summary>Only while no space uses it, so the last profile always stays.</summary>
    public bool CanDeleteProfile(ProfileState profile) => !SpacesUsing(profile).Any() && Profiles.Count > 1;

    /// <summary>Deletes the profile, its history and its website data. The data is wiped 2 s later, as on the Mac.</summary>
    public async Task DeleteProfileAsync(ProfileState profile, TimeSpan? wipeDelay = null)
    {
        if (!CanDeleteProfile(profile)) return;
        RemoveHistory(profile.Id);
        Profiles.Remove(profile);
        ScheduleSave();
        if (_files is null) return;
        await Task.Delay(wipeDelay ?? TimeSpan.FromSeconds(2)).ConfigureAwait(true);
        await _engine.DeleteProfileDataAsync(profile).ConfigureAwait(true);
    }

    // ── Split view (BrowserState.swift:1855-1877) ─────────────────────────────

    public void OpenSplit(TabState tab)
    {
        if (CurrentSpace is not { } space || !space.AllTabs.Contains(tab) || ReferenceEquals(tab, SelectedTab)) return;
        SplitTabId = tab.Id;
        Wake(tab);
    }

    public void CloseSplit() => SplitTabId = null;

    private static int IndexWhere<T>(ObservableCollection<T> list, Func<T, bool> predicate)
    {
        for (var i = 0; i < list.Count; i++) if (predicate(list[i])) return i;
        return -1;
    }
}

/// <summary>Icon helpers shared by tabs, favorites and spaces.</summary>
public static class Icons
{
    /// <summary>
    /// An SF Symbol name is ASCII letters, digits and dots ("star.fill"); anything else is
    /// treated as an emoji.
    /// </summary>
    public static bool IsSymbol(string icon) =>
        icon.Length > 0 && icon.All(c => c is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '.');
}
