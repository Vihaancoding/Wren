using System.Collections.ObjectModel;
using Wren.Core.Models;

namespace Wren.Core.State;

/// <summary>A profile: a name plus its own isolated website data and history (Models/Profile.swift).</summary>
public sealed class ProfileState : Observable
{
    private string _name;

    public ProfileState(Guid id, string name, string? arcProfile = null)
    {
        Id = id;
        _name = name;
        ArcProfile = arcProfile;
    }

    /// <summary>Also the key of the profile's web data (a WebView2 profile name on Windows).</summary>
    public Guid Id { get; }
    public string Name { get => _name; set => Set(ref _name, value); }
    public string? ArcProfile { get; set; }

    /// <summary>
    /// WebView2 profile names allow only a restricted ASCII set, so the profile ID is used,
    /// never the user-entered name.
    /// </summary>
    public string EngineProfileName => "wren-" + Id.ToString("N");

    public ProfileRecord ToRecord() => new() { Id = Id, Name = Name, ArcProfile = ArcProfile };
}

/// <summary>A Space: name, colour, icon, profile, and its own tabs and favorites (Models/Space.swift).</summary>
public sealed class SpaceState : Observable
{
    private string _name;
    private string _colorHex;
    private string _icon;
    private Guid _profileId;
    private Guid? _selectedTabId;

    public SpaceState(Guid id, string name, string colorHex, string icon, Guid profileId)
    {
        Id = id;
        _name = name;
        _colorHex = colorHex;
        _icon = icon;
        _profileId = profileId;
    }

    /// <summary>Expects a normalised record, whose profile ID is set.</summary>
    public static SpaceState FromRecord(SpaceRecord record, DateTimeOffset now)
    {
        var space = new SpaceState(record.Id, record.Name, record.ColorHex, record.Icon,
                                   record.ProfileId ?? record.DataStoreId ?? Guid.NewGuid());
        foreach (var t in record.Pinned) space.PinnedTabs.Add(TabState.FromRecord(t, pinned: true, now));
        foreach (var t in record.Tabs) space.Tabs.Add(TabState.FromRecord(t, pinned: false, now));
        foreach (var f in record.Favorites ?? []) space.Favorites.Add(f);
        space._selectedTabId = record.SelectedTabId;
        return space;
    }

    public Guid Id { get; }
    public string Name { get => _name; set => Set(ref _name, value); }
    public string ColorHex { get => _colorHex; set => Set(ref _colorHex, value); }
    public string Icon { get => _icon; set => Set(ref _icon, value); }
    public Guid ProfileId { get => _profileId; set => Set(ref _profileId, value); }
    public Guid? SelectedTabId { get => _selectedTabId; set { if (Set(ref _selectedTabId, value)) OnPropertyChanged(nameof(SelectedTab)); } }

    public ObservableCollection<TabState> PinnedTabs { get; } = [];
    /// <summary>"Today": unpinned tabs, newest first.</summary>
    public ObservableCollection<TabState> Tabs { get; } = [];
    /// <summary>The favorites grid. Favorites are bookmarks, never tabs.</summary>
    public ObservableCollection<Bookmark> Favorites { get; } = [];
    /// <summary>Memory only; never saved.</summary>
    public ObservableCollection<TabState> PrivateTabs { get; } = [];

    /// <summary>Pinned, Today and private tabs, in that order (Space.swift:83).</summary>
    public IEnumerable<TabState> AllTabs => PinnedTabs.Concat(Tabs).Concat(PrivateTabs);

    public TabState? SelectedTab => SelectedTabId is Guid id ? AllTabs.FirstOrDefault(t => t.Id == id) : null;

    /// <summary>Folder names of pinned tabs in first-appearance order (Space.swift:88-97).</summary>
    public IReadOnlyList<string> PinnedFolders =>
        PinnedTabs.Select(t => t.Folder).OfType<string>().Distinct(StringComparer.Ordinal).ToList();

    public SpaceRecord ToRecord(Func<TabState, TabRecord> tabRecord) => new()
    {
        Id = Id,
        Name = Name,
        ColorHex = ColorHex,
        Icon = Icon,
        ProfileId = ProfileId,
        Pinned = PinnedTabs.Select(tabRecord).ToList(),
        Tabs = Tabs.Select(tabRecord).ToList(),
        // A private tab's id is never written, not even as the selection (Space.swift:73-74).
        SelectedTabId = PrivateTabs.Any(t => t.Id == SelectedTabId) ? null : SelectedTabId,
        Favorites = Favorites.Select(f => f.Clone()).ToList(),
    };

    internal static void Replace<T>(ObservableCollection<T> target, IEnumerable<T> items)
    {
        var list = items.ToList();
        target.Clear();
        foreach (var item in list) target.Add(item);
    }
}
